using TokyoWS.Connectors.Contract;
using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Knowledge.Contract;
using TokyoWS.Engine.Modules.Runs.Contract;
using TokyoWS.Engine.Modules.Selection.Contract;
using TokyoWS.Engine.Modules.Stages.Contract;
using TokyoWS.Engine.Modules.Stages.Store;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Stages.Domain;

internal sealed record AttemptJob(AttemptRequest Request, WorkspaceLease? Lease, string? KnowledgeQuery);

internal sealed record AttemptJobResult(AttemptResult Result, string? Diff);

internal sealed class AttemptJobHandler(
    StageStore store,
    StageScheduler scheduler,
    ContextAssembler assembler,
    ResultApplier applier,
    IRuns runs,
    IAttemptRunner runner,
    IWorkspace workspace,
    IKnowledge knowledge,
    ISelection selection,
    EngineOptions options,
    IEventBus events)
    : JobHandler<AttemptJob, AttemptJobResult>
{
    public override string Kind => StageScheduler.AttemptJobKind;

    protected override async Task<AttemptJob?> PrepareAsync(DbSession session, Job job)
    {
        var attempt = await store.GetAttemptAsync(session, job.RefId);

        var resumed = attempt?.State == AttemptState.Running && job.Tries > 1;
        if (attempt is null || (attempt.State != AttemptState.Queued && !resumed))
        {
            return null;
        }

        var run = await runs.GetAsync(session, attempt.RunId);
        if (run is null || RunStates.IsFinal(run.State) || run.State == RunState.Blocked)
        {
            await StageStore.SetStateAsync(session, attempt.Id, AttemptState.Discarded);
            return null;
        }

        var stage = scheduler.FlowFor(run).Stage(attempt.StageKey);
        if (!resumed)
        {
            await store.MarkRunningAsync(session, attempt.Id);
            await events.PublishAsync(session, new AttemptStarted(run.Id, attempt.Id, stage.Key, stage.Name, attempt.AgentLabel, attempt.Area));
        }

        var request = await assembler.BuildAsync(session, run, stage, attempt);
        if (request.Agent is { } pinned)
        {
            var choice = await selection.SelectAsync(session, run.Id, attempt.Id, attempt.GoalKey, pinned, CancellationToken.None);
            if (choice.Agent is null)
            {
                await applier.ApplyAsync(session, attempt.Id, AttemptResult.Error(choice.Problem!), null);
                return null;
            }

            request = request with { Agent = choice.Agent };
        }

        var lease = run.WorkspacePath is null ? null : new WorkspaceLease(run.Id, run.RepositoryKey, run.WorkspacePath, run.WorkspaceBase ?? string.Empty);
        var knowledgeQuery = stage.OutputKind == OutputKind.Analysis ? run.WorkItem.Title : null;
        return new AttemptJob(request, lease, knowledgeQuery);
    }

    protected override async Task<AttemptJobResult> ExecuteAsync(AttemptJob input, CancellationToken cancellationToken)
    {
        var request = input.Request;
        if (input.KnowledgeQuery is not null && options.AnalysisKnowledgeHits > 0)
        {
            var search = await knowledge.SearchAsync(input.KnowledgeQuery, options.AnalysisKnowledgeHits, cancellationToken);
            request = request with { Context = [.. request.Context, KnowledgeSection(search)] };
        }

        var snapshotName = $"{request.RunId}/{request.AttemptId}";
        string? snapshot = null;
        if (input.Lease is not null && request.WorkspacePath is not null)
        {
            var saved = await workspace.SnapshotAsync(input.Lease, snapshotName, cancellationToken);
            snapshot = saved.IsSuccess ? saved.Value : null;
        }

        var result = await runner.RunAsync(request, cancellationToken);
        if (snapshot is not null && result.Status == AttemptStatus.Errored)
        {
            var unfinished = await workspace.GetChangesSinceAsync(input.Lease!, snapshot, cancellationToken);
            if (unfinished.IsSuccess && !string.IsNullOrWhiteSpace(unfinished.Value))
            {
                result = result with
                {
                    Evidence =
                    [
                        .. result.Evidence,
                        new EvidenceItem(ContextAssembler.UnfinishedChangesKind, $"Unfinished changes since snapshot refs/tokyows/{snapshotName}", ContextCompactor.FilterDiff(unfinished.Value), Labels.WorkflowEngine),
                    ],
                };
            }
        }

        string? diff = null;
        if (result.Status == AttemptStatus.Completed && request.OutputKind == OutputKind.Implementation && input.Lease is not null)
        {
            var changes = await workspace.GetChangesAsync(input.Lease, cancellationToken);
            diff = changes.IsSuccess ? ContextCompactor.FilterDiff(changes.Value ?? string.Empty) : $"The diff could not be read: {changes.Error}";
        }

        return new AttemptJobResult(result, diff);
    }

    protected override Task CompleteAsync(DbSession session, Job job, AttemptJob input, AttemptJobResult output) =>
        applier.ApplyAsync(session, job.RefId, output.Result, output.Diff);

    public override Task AbandonAsync(DbSession session, Job job, string reason) =>
        applier.ApplyAsync(session, job.RefId, AttemptResult.Error($"The attempt failed repeatedly: {reason}"), null);

    private static ContextSection KnowledgeSection(KnowledgeSearch search) =>
        new("Related knowledge", ContextCompactor.FormatKnowledge(search));
}
