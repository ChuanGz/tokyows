using System.Security.Cryptography;
using System.Text;
using TokyoWS.Connectors.Contract;
using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Alerts.Contract;
using TokyoWS.Engine.Modules.Controls.Contract;
using TokyoWS.Engine.Modules.Crew.Contract;
using TokyoWS.Engine.Modules.Decisions.Contract;
using TokyoWS.Engine.Modules.Escalations.Contract;
using TokyoWS.Engine.Modules.Flows.Contract;
using TokyoWS.Engine.Modules.Gates.Contract;
using TokyoWS.Engine.Modules.Repositories.Contract;
using TokyoWS.Engine.Modules.Runs.Contract;

namespace TokyoWS.Engine.Modules.Controls.Domain;

internal sealed class Controls(
    Database database,
    IRuns runs,
    IGates gates,
    IDecisions decisions,
    IAlerts alerts,
    IEscalations escalations,
    IFlows flows,
    IAgents agents,
    IEnumerable<IWorkItemSource> sources,
    IWorkspace workspace,
    IRepositoryResolver repositories,
    EngineOptions options,
    IEventBus events) : IControls
{
    private const string StartCommand = "start-run";

    public async Task<ControlResult> StartRunAsync(StartRunCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.RequestId) || string.IsNullOrWhiteSpace(command.Source) || string.IsNullOrWhiteSpace(command.Key))
        {
            return ControlResult.Fail(ControlErrorKind.Invalid, "Source, key, and request ID are required.");
        }

        var hash = StartHash(command);
        await using (var check = await database.BeginAsync(cancellationToken))
        {
            var earlier = await ReceiptAsync(check, command.RequestId, StartCommand, hash);
            if (earlier is not null)
            {
                return earlier;
            }
        }

        if (flows.Problems.Count > 0)
        {
            return ControlResult.Fail(ControlErrorKind.Invalid, $"The flow definition has problems: {string.Join("; ", flows.Problems.Select(problem => $"{problem.Subject}: {problem.Message}"))}");
        }

        var source = sources.FirstOrDefault(candidate => string.Equals(candidate.Source, command.Source, StringComparison.OrdinalIgnoreCase));
        if (source is null)
        {
            return ControlResult.Fail(ControlErrorKind.Invalid, $"Unknown work item source '{command.Source}'. Known: {string.Join(", ", sources.Select(candidate => candidate.Source))}.");
        }

        var item = await source.GetAsync(command.Key.Trim(), cancellationToken);
        if (!item.IsSuccess)
        {
            return ControlResult.Fail(item.Error!.Kind == ConnectorErrorKind.NotFound ? ControlErrorKind.NotFound : ControlErrorKind.Unavailable, $"The work item could not be read: {item.Error}");
        }

        var resolution = await repositories.ResolveAsync(item.Value!, command.RepositoryKey, cancellationToken);
        if (resolution.RepositoryKey is not { } repositoryKey)
        {
            return ControlResult.Fail(ControlErrorKind.Invalid, $"No repository could be chosen for {item.Value!.Reference.Key}: {resolution.Reason}");
        }

        var runId = Ids.New("run");
        var lease = await workspace.PrepareAsync(runId, repositoryKey, item.Value!.Reference.Key, cancellationToken);
        if (!lease.IsSuccess)
        {
            return ControlResult.Fail(ControlErrorKind.Unavailable, $"The working copy could not be prepared: {lease.Error}");
        }

        await using var session = await database.BeginAsync(cancellationToken);
        var raced = await ReceiptAsync(session, command.RequestId, StartCommand, hash);
        if (raced is not null)
        {
            return raced;
        }

        var activeRun = await session.ScalarAsync<string>(
            """
            SELECT id FROM runs WHERE workspace_path = @Path COLLATE NOCASE
            AND (state NOT IN ('Done', 'Cancelled', 'Failed')
                 OR EXISTS (SELECT 1 FROM jobs WHERE jobs.run_id = runs.id AND jobs.status = 'running'))
            LIMIT 1
            """, new { lease.Value!.Path });
        if (activeRun is not null)
        {
            return ControlResult.Fail(ControlErrorKind.Conflict, $"This checkout is already in use by run {activeRun}.");
        }

        await flows.RecordActiveVersionAsync(session);
        await runs.CreateAsync(session, new NewRun(runId, item.Value!, repositoryKey, lease.Value!.Path, lease.Value.BaseRevision, flows.Active.Version, (await agents.CurrentAsync(session)).Key, options.OperatorLabel));
        var run = (await runs.GetAsync(session, runId))!;
        var result = ControlResult.Ok(runId, run.Revision, $"Run started for {run.WorkLabel}.");
        await runs.SaveReceiptAsync(session, command.RequestId, StartCommand, hash, EngineJson.Serialize(result));
        await session.CommitAsync();
        return result;
    }

    public async Task<ControlResult> ApplyAsync(string runId, RunControlCommand command, CancellationToken cancellationToken)
    {
        if (!ControlActions.All.Contains(command.Action))
        {
            return ControlResult.Fail(ControlErrorKind.Invalid, $"Unknown action '{command.Action}'.", runId);
        }

        if (string.IsNullOrWhiteSpace(command.RequestId))
        {
            return ControlResult.Fail(ControlErrorKind.Invalid, "A request ID is required.", runId);
        }

        var hash = Hash(new { runId, command = command with { RequestId = string.Empty } });
        await using var session = await database.BeginAsync(cancellationToken);
        var earlier = await ReceiptAsync(session, command.RequestId, command.Action, hash);
        if (earlier is not null)
        {
            return earlier;
        }

        var run = await runs.GetAsync(session, runId);
        if (run is null)
        {
            return ControlResult.Fail(ControlErrorKind.NotFound, $"Run '{runId}' was not found.", runId);
        }

        if (run.Revision != command.ExpectedRevision)
        {
            return ControlResult.Fail(ControlErrorKind.Conflict, $"The run changed since you loaded it (now revision {run.Revision}). Refresh and try again.", runId);
        }

        var outcome = command.Action switch
        {
            ControlActions.Approve => await DecideGateAsync(session, run, command, approved: true),
            ControlActions.Reject => await DecideGateAsync(session, run, command, approved: false),
            ControlActions.Decide => await DecideAsync(session, run, command),
            ControlActions.Cancel => await CancelAsync(session, run, command),
            ControlActions.Resume => await ResumeAsync(session, run, command),
            ControlActions.ResolveAlert => await ResolveAlertAsync(session, run, command),
            _ => await AdviceFeedbackAsync(session, run, command),
        };

        if (!outcome.Succeeded)
        {
            return outcome;
        }

        var after = await runs.BumpRevisionAsync(session, runId);
        var result = ControlResult.Ok(runId, after.Revision, outcome.Message);
        await runs.SaveReceiptAsync(session, command.RequestId, command.Action, hash, EngineJson.Serialize(result));
        await session.CommitAsync();
        return result;
    }

    private async Task<ControlResult> DecideGateAsync(DbSession session, RunRecord run, RunControlCommand command, bool approved)
    {
        var gate = command.TargetId is null ? null : await gates.GetAsync(session, command.TargetId);
        if (gate is null || gate.RunId != run.Id)
        {
            return ControlResult.Fail(ControlErrorKind.NotFound, "The gate was not found on this run.", run.Id);
        }

        if (gate.Status != GateStatus.Open)
        {
            return ControlResult.Fail(ControlErrorKind.Conflict, $"The gate was already {gate.Status.ToString().ToLowerInvariant()}.", run.Id);
        }

        if (!approved && string.IsNullOrWhiteSpace(command.Note))
        {
            return ControlResult.Fail(ControlErrorKind.Invalid, "A rejection needs a reason, so the Agent knows what to change.", run.Id);
        }

        if (command.ReworkTarget is not null && flows.ForVersion(run.FlowVersion).Stages.All(stage => stage.Key != command.ReworkTarget))
        {
            return ControlResult.Fail(ControlErrorKind.Invalid, $"Unknown stage '{command.ReworkTarget}'.", run.Id);
        }

        await gates.DecideAsync(session, gate.Id, approved, options.OperatorLabel, command.Note, approved ? null : command.ReworkTarget);
        var what = gate.GateKey == GateKeys.CompletionConfirmation ? "completion" : gate.GateKey;
        return ControlResult.Ok(run.Id, run.Revision, approved ? $"Approved {what}." : $"Rejected {what}: {command.Note}");
    }

    private async Task<ControlResult> DecideAsync(DbSession session, RunRecord run, RunControlCommand command)
    {
        var decision = command.TargetId is null ? null : await decisions.GetAsync(session, command.TargetId);
        if (decision is null || decision.RunId != run.Id)
        {
            return ControlResult.Fail(ControlErrorKind.NotFound, "The decision was not found on this run.", run.Id);
        }

        if (decision.Status != DecisionStatus.Pending)
        {
            return ControlResult.Fail(ControlErrorKind.Conflict, "The decision was already made.", run.Id);
        }

        if (string.IsNullOrWhiteSpace(command.Choice))
        {
            return ControlResult.Fail(ControlErrorKind.Invalid, "A decision needs a choice.", run.Id);
        }

        await decisions.DecideAsync(session, decision.Id, command.Choice.Trim(), command.Note, options.OperatorLabel);
        return ControlResult.Ok(run.Id, run.Revision, $"Decided: {Prose.Sentence(command.Choice)}");
    }

    private async Task<ControlResult> CancelAsync(DbSession session, RunRecord run, RunControlCommand command)
    {
        if (RunStates.IsFinal(run.State))
        {
            return ControlResult.Fail(ControlErrorKind.NotAllowed, $"The run is already {run.State}.", run.Id);
        }

        var reason = string.IsNullOrWhiteSpace(command.Note) ? "Cancelled by the operator." : command.Note;
        await runs.ChangeStateAsync(session, run.Id, RunState.Cancelled, run.StageKey, run.StageNumber, reason, options.OperatorLabel);
        await alerts.ResolveOpenAsync(session, run.Id, Enum.GetValues<AlertKind>(), options.OperatorLabel, "The run was cancelled.");
        return ControlResult.Ok(run.Id, run.Revision, "Run cancelled.");
    }

    private async Task<ControlResult> ResumeAsync(DbSession session, RunRecord run, RunControlCommand command)
    {
        if (run.State != RunState.Blocked)
        {
            return ControlResult.Fail(ControlErrorKind.NotAllowed, $"Only a blocked run can be resumed; this run is {run.State}.", run.Id);
        }

        var reason = string.IsNullOrWhiteSpace(command.Note) ? "Try again." : command.Note;
        await alerts.ResolveOpenAsync(session, run.Id, [AlertKind.Blocker, AlertKind.Execution], options.OperatorLabel, $"Resumed: {reason}");
        await events.PublishAsync(session, new RunResumeRequested(run.Id, options.OperatorLabel, reason));
        return ControlResult.Ok(run.Id, run.Revision, "Run resumed.");
    }

    private async Task<ControlResult> ResolveAlertAsync(DbSession session, RunRecord run, RunControlCommand command)
    {
        var alert = command.TargetId is null ? null : await alerts.GetAsync(session, command.TargetId);
        if (alert is null || alert.RunId != run.Id)
        {
            return ControlResult.Fail(ControlErrorKind.NotFound, "The alert was not found on this run.", run.Id);
        }

        await alerts.ResolveAsync(session, alert.Id, options.OperatorLabel, command.Note);
        return ControlResult.Ok(run.Id, run.Revision, "Alert resolved.");
    }

    private async Task<ControlResult> AdviceFeedbackAsync(DbSession session, RunRecord run, RunControlCommand command)
    {
        var guidance = command.TargetId is null ? null : await escalations.GetAsync(session, command.TargetId);
        if (guidance is null || guidance.RunId != run.Id)
        {
            return ControlResult.Fail(ControlErrorKind.NotFound, "The guidance request was not found on this run.", run.Id);
        }

        if (command.Choice is not ("confirmed" or "corrected"))
        {
            return ControlResult.Fail(ControlErrorKind.Invalid, "Advice feedback must be 'confirmed' or 'corrected'.", run.Id);
        }

        if (command.Choice == "corrected" && string.IsNullOrWhiteSpace(command.Note))
        {
            return ControlResult.Fail(ControlErrorKind.Invalid, "A correction needs a note with the right advice.", run.Id);
        }

        await escalations.RecordFeedbackAsync(session, guidance.Id, command.Choice, command.Note, options.OperatorLabel);
        return ControlResult.Ok(run.Id, run.Revision, $"Advice marked {command.Choice}.");
    }

    private async Task<ControlResult?> ReceiptAsync(DbSession session, string requestId, string command, string hash)
    {
        try
        {
            var stored = await runs.FindReceiptAsync(session, requestId, command, hash);
            return stored is null ? null : EngineJson.Deserialize<ControlResult>(stored);
        }
        catch (ReceiptConflictException exception)
        {
            return ControlResult.Fail(ControlErrorKind.Conflict, exception.Message);
        }
    }

    private static string Hash<T>(T value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(EngineJson.Serialize(value))));

    internal static string StartHash(StartRunCommand command) => Hash(command with { RequestId = string.Empty });
}
