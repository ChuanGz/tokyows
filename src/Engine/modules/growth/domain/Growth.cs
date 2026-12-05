using System.Globalization;
using Microsoft.Data.Sqlite;
using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Crew.Contract;
using TokyoWS.Engine.Modules.Flows.Contract;
using TokyoWS.Engine.Modules.Growth.Contract;
using TokyoWS.Engine.Modules.Skills.Contract;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Growth.Domain;

internal sealed class Growth(
    Database database,
    IJobScheduler jobs,
    GrowthSignals signals,
    ISkills skills,
    IAgents agents,
    IFlows flows,
    EngineOptions options,
    TimeProvider clock) : IGrowth
{
    public const string JobKind = "growth-evaluation";

    public const string JobScope = "growth";

    public static readonly IReadOnlyList<string> DefaultRubric =
    [
        "Addresses the cause shown in the evidence",
        "Keeps the Agent within its role and permissions",
        "Does not make other stages' work harder",
        "Is specific enough to follow without guessing",
    ];

    private const string Columns = "id, target_kind, target_id, base_version, title, evidence, signal_key, change_json, rubric_json, status, evaluation_json, approved_by, approved_at, predecessor_version, activated_version, activated_at, rolled_back_at, note, revision, created_by, created_at";

    public Task<IReadOnlyList<GrowthSignal>> SignalsAsync(DbSession session) => signals.FindAsync(session);

    public async Task<IReadOnlyList<ProposalRecord>> ListAsync(DbSession session)
    {
        var proposals = await session.QueryAsync($"SELECT {Columns} FROM growth_proposals ORDER BY created_at DESC LIMIT 100", Map);
        var now = clock.GetUtcNow();
        var withAdoption = new List<ProposalRecord>();
        foreach (var proposal in proposals)
        {
            withAdoption.Add(proposal is { SignalKey: { } key, ActivatedAt: { } activatedAt }
                ? proposal with { Adoption = await signals.AdoptionAsync(session, key, activatedAt, proposal.RolledBackAt ?? now) }
                : proposal);
        }

        return withAdoption;
    }

    public Task<VersionResult<ProposalRecord>> CreateAsync(CreateProposalCommand command, CancellationToken cancellationToken) =>
        Receipts.OnceAsync(database, clock, command.RequestId, "create-proposal", command with { RequestId = string.Empty }, async session =>
        {
            var title = (command.Title ?? string.Empty).Trim();
            var evidence = (command.Evidence ?? string.Empty).Trim();
            var rubric = (command.Rubric ?? []).Select(item => item.Trim()).Where(item => item.Length > 0).ToList();
            var problems = new List<string>();
            if (title.Length == 0)
            {
                problems.Add("The proposal needs a title.");
            }

            if (evidence.Length == 0)
            {
                problems.Add("The proposal needs evidence: what went wrong, and where.");
            }

            var (baseVersion, changeProblems) = await CheckChangeAsync(session, command.TargetKind, command.TargetId, command.Change);
            problems.AddRange(changeProblems);
            if (problems.Count > 0)
            {
                return VersionResult.Fail<ProposalRecord>(ControlErrorKind.Invalid, "The proposal has problems.", problems);
            }

            var now = clock.GetUtcNow();
            var record = new ProposalRecord(
                Ids.New("grw"), command.TargetKind, command.TargetId, baseVersion, title, evidence, command.SignalKey, command.Change, rubric.Count == 0 ? DefaultRubric : rubric,
                ProposalStatus.Draft, null, null, null, null, null, null, null, null, 1, options.OperatorLabel, now);
            await session.ExecuteAsync(
                $"""
                INSERT INTO growth_proposals ({Columns}, updated_at)
                VALUES (@Id, @TargetKind, @TargetId, @BaseVersion, @Title, @Evidence, @SignalKey, @Change, @Rubric, @Status, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 1, @CreatedBy, @CreatedAt, @CreatedAt)
                """,
                new
                {
                    record.Id,
                    record.TargetKind,
                    record.TargetId,
                    record.BaseVersion,
                    record.Title,
                    record.Evidence,
                    record.SignalKey,
                    Change = EngineJson.Serialize(record.Change),
                    Rubric = EngineJson.Serialize(record.Rubric),
                    Status = record.Status.ToString(),
                    record.CreatedBy,
                    record.CreatedAt,
                });
            return VersionResult.Ok<ProposalRecord>(record, $"Proposal '{title}' drafted against {record.TargetKind} {record.TargetId} version {baseVersion}.");
        }, cancellationToken);

    public Task<VersionResult<ProposalRecord>> EvaluateAsync(string proposalId, ProposalActionCommand command, CancellationToken cancellationToken) =>
        TransitionAsync(proposalId, command, "evaluate-proposal", [ProposalStatus.Draft, ProposalStatus.EvaluationFailed], async (session, proposal) =>
        {
            await jobs.EnqueueAsync(session, JobScope, JobKind, proposal.Id);
            return (ProposalStatus.Evaluating, "The before/after evaluation is queued.");
        }, cancellationToken);

    public Task<VersionResult<ProposalRecord>> ApproveAsync(string proposalId, ProposalActionCommand command, CancellationToken cancellationToken) =>
        TransitionAsync(proposalId, command, "approve-proposal", [ProposalStatus.Evaluated], async (session, proposal) =>
        {
            await session.ExecuteAsync(
                "UPDATE growth_proposals SET approved_by = @Actor, approved_at = @Now WHERE id = @Id",
                new { proposal.Id, Actor = options.OperatorLabel, Now = clock.GetUtcNow() });
            return (ProposalStatus.Approved, $"Approved by {options.OperatorLabel}. Activate it to write the new version.");
        }, cancellationToken);

    public Task<VersionResult<ProposalRecord>> RejectAsync(string proposalId, ProposalActionCommand command, CancellationToken cancellationToken) =>
        TransitionAsync(proposalId, command, "reject-proposal", [ProposalStatus.Draft, ProposalStatus.Evaluated, ProposalStatus.EvaluationFailed, ProposalStatus.Approved], (_, _) =>
            Task.FromResult((ProposalStatus.Rejected, "Rejected. Nothing was changed.")), cancellationToken);

    public async Task<VersionResult<ProposalRecord>> ActivateAsync(string proposalId, ProposalActionCommand command, CancellationToken cancellationToken)
    {
        var proposal = await ReadAsync(proposalId, cancellationToken);
        if (proposal is null)
        {
            return NotFound(proposalId);
        }

        if (proposal.Status == ProposalStatus.Active)
        {
            return VersionResult.Ok<ProposalRecord>(proposal, "Already active.");
        }

        if (proposal.Status != ProposalStatus.Approved)
        {
            return VersionResult.Fail<ProposalRecord>(ControlErrorKind.NotAllowed, $"Only an approved proposal can be activated; this one is {Describe(proposal.Status)}.");
        }

        if (proposal.Revision != command.ExpectedRevision)
        {
            return Stale(proposal);
        }

        var applied = await ApplyAsync(proposal, $"growth:{proposal.Id}:activate", cancellationToken);
        if (applied.Error is { } error)
        {
            return VersionResult.Fail<ProposalRecord>(error.Kind, error.Message, error.Problems);
        }

        return await FinishAsync(proposal, ProposalStatus.Active, $"Activated as {proposal.TargetKind} version {applied.Version}; the predecessor is version {proposal.BaseVersion}.", session =>
            session.ExecuteAsync(
                "UPDATE growth_proposals SET predecessor_version = @Predecessor, activated_version = @Activated, activated_at = @Now WHERE id = @Id",
                new { proposal.Id, Predecessor = proposal.BaseVersion, Activated = applied.Version, Now = clock.GetUtcNow() }), cancellationToken);
    }

    public async Task<VersionResult<ProposalRecord>> RollbackAsync(string proposalId, ProposalActionCommand command, CancellationToken cancellationToken)
    {
        var proposal = await ReadAsync(proposalId, cancellationToken);
        if (proposal is null)
        {
            return NotFound(proposalId);
        }

        if (proposal.Status == ProposalStatus.RolledBack)
        {
            return VersionResult.Ok<ProposalRecord>(proposal, "Already rolled back.");
        }

        if (proposal.Status != ProposalStatus.Active || proposal.ActivatedVersion is not { } activated || proposal.PredecessorVersion is not { } predecessor)
        {
            return VersionResult.Fail<ProposalRecord>(ControlErrorKind.NotAllowed, $"Only an active proposal can be rolled back; this one is {Describe(proposal.Status)}.");
        }

        if (proposal.Revision != command.ExpectedRevision)
        {
            return Stale(proposal);
        }

        var restored = await RestoreAsync(proposal, activated, predecessor, $"growth:{proposal.Id}:rollback", cancellationToken);
        if (restored.Error is { } error)
        {
            return VersionResult.Fail<ProposalRecord>(error.Kind, error.Message, error.Problems);
        }

        return await FinishAsync(proposal, ProposalStatus.RolledBack, $"Rolled back: {proposal.TargetKind} version {restored.Version} restores version {predecessor}.", session =>
            session.ExecuteAsync("UPDATE growth_proposals SET rolled_back_at = @Now WHERE id = @Id", new { proposal.Id, Now = clock.GetUtcNow() }), cancellationToken);
    }

    internal static Task<ProposalRecord?> GetAsync(DbSession session, string id) =>
        session.SingleAsync($"SELECT {Columns} FROM growth_proposals WHERE id = @Id", Map, new { Id = id });

    internal Task RecordEvaluationAsync(DbSession session, string id, ProposalEvaluation evaluation) =>
        session.ExecuteAsync(
            "UPDATE growth_proposals SET status = @Status, evaluation_json = @Evaluation, revision = revision + 1, updated_at = @Now WHERE id = @Id AND status = @Evaluating",
            new
            {
                Id = id,
                Status = (evaluation.Result is null ? ProposalStatus.EvaluationFailed : ProposalStatus.Evaluated).ToString(),
                Evaluation = EngineJson.Serialize(evaluation),
                Evaluating = ProposalStatus.Evaluating.ToString(),
                Now = clock.GetUtcNow(),
            });

    internal async Task<(string Target, string Before, string After)?> CompareTextsAsync(DbSession session, ProposalRecord proposal)
    {
        switch (proposal.TargetKind)
        {
            case GrowthTargets.Skill:
                var history = await skills.HistoryAsync(session, proposal.TargetId);
                var skill = history.FirstOrDefault(version => version.Version == proposal.BaseVersion);
                return skill is null ? null : ($"Skill '{proposal.TargetId}'", skill.Instructions, proposal.Change.Instructions ?? string.Empty);
            case GrowthTargets.Agent:
                var team = await agents.PinnedAsync(session, proposal.BaseVersion.ToString(CultureInfo.InvariantCulture));
                var agent = team.Agents.FirstOrDefault(candidate => candidate.Id == proposal.TargetId);
                return agent is null || proposal.Change.Agent is null ? null : ($"Agent {agent.Label}", AgentText(agent), AgentText(proposal.Change.Agent));
            case GrowthTargets.Flow:
                var view = await flows.ViewAsync(session);
                var revision = view.History.FirstOrDefault(entry => entry.Revision == proposal.BaseVersion);
                return revision is null || proposal.Change.Flow is null ? null : ($"Flow '{proposal.TargetId}'", EngineJson.Serialize(flows.ForVersion(revision.Version)), EngineJson.Serialize(proposal.Change.Flow with { Version = string.Empty }));
            default:
                return null;
        }
    }

    private async Task<(long BaseVersion, List<string> Problems)> CheckChangeAsync(DbSession session, string targetKind, string targetId, ProposalChange? change)
    {
        var problems = new List<string>();
        if (change is null || new object?[] { change.Instructions, change.Agent, change.Flow }.Count(part => part is not null) != 1)
        {
            return (0, ["A proposal changes exactly one thing: skill instructions, one Agent, or the flow."]);
        }

        switch (targetKind)
        {
            case GrowthTargets.Skill:
                var skill = (await skills.CurrentAsync(session)).FirstOrDefault(candidate => candidate.SkillId == targetId);
                if (skill is null)
                {
                    return (0, [$"Skill '{targetId}' does not exist."]);
                }

                if (string.IsNullOrWhiteSpace(change.Instructions))
                {
                    problems.Add("A skill proposal needs the new instructions.");
                }
                else if (change.Instructions.Trim() == skill.Instructions.Trim())
                {
                    problems.Add("The new instructions are the same as the current ones.");
                }

                return (skill.Version, problems);

            case GrowthTargets.Agent:
                var team = await agents.CurrentAsync(session);
                var current = team.Agents.FirstOrDefault(agent => agent.Id == targetId);
                if (current is null)
                {
                    return (0, [$"Agent '{targetId}' is not on the team."]);
                }

                if (change.Agent is null || change.Agent.Id != targetId || change.Agent.RoleKey != current.RoleKey)
                {
                    return (team.Version, ["An Agent proposal must change that same Agent and keep its role."]);
                }

                if (AgentText(change.Agent) == AgentText(current))
                {
                    problems.Add("The proposed profile is the same as the current one.");
                }

                problems.AddRange(await agents.ProblemsAsync(session, Replace(team, change.Agent)));
                return (team.Version, problems);

            case GrowthTargets.Flow:
                var view = await flows.ViewAsync(session);
                if (view.Active.Key != targetId || change.Flow is null)
                {
                    return (view.Revision, [$"A flow proposal must target the active flow '{view.Active.Key}'."]);
                }

                if (EngineJson.Serialize(change.Flow with { Version = string.Empty }) == EngineJson.Serialize(view.Active with { Version = string.Empty }))
                {
                    problems.Add("The proposed flow is the same as the active one.");
                }

                problems.AddRange(flows.Validate(change.Flow, Staffed()).Select(problem => $"{problem.Subject}: {problem.Message}"));
                return (view.Revision, problems);

            default:
                return (0, [$"'{targetKind}' is not a target. Targets are {string.Join(", ", GrowthTargets.All)}."]);
        }
    }

    private async Task<Applied> ApplyAsync(ProposalRecord proposal, string requestId, CancellationToken cancellationToken)
    {
        var notes = $"Growth {proposal.Id}: {proposal.Title}";
        switch (proposal.TargetKind)
        {
            case GrowthTargets.Skill:
                var skill = await skills.SaveAsync(new SaveSkillCommand(requestId, proposal.TargetId, proposal.BaseVersion, proposal.Change.Instructions!, notes), cancellationToken);
                return skill.Succeeded ? new Applied(skill.Value!.Version, null) : Failed(skill);
            case GrowthTargets.Agent:
                TeamVersion current;
                await using (var session = await database.ReadAsync(cancellationToken))
                {
                    current = await agents.CurrentAsync(session);
                }

                var team = await agents.SaveAsync(new SaveTeamCommand(requestId, proposal.BaseVersion, notes, Replace(current, proposal.Change.Agent!)), cancellationToken);
                return team.Succeeded ? new Applied(team.Value!.Version, null) : Failed(team);
            default:
                var flow = await flows.ActivateAsync(new ActivateFlowCommand(requestId, proposal.BaseVersion, proposal.Change.Flow!, notes), Staffed(), cancellationToken);
                return flow.Succeeded ? new Applied(flow.Value!.Revision, null) : Failed(flow);
        }
    }

    private async Task<Applied> RestoreAsync(ProposalRecord proposal, long activated, long predecessor, string requestId, CancellationToken cancellationToken)
    {
        var notes = $"Rollback of growth {proposal.Id}: {proposal.Title}";
        switch (proposal.TargetKind)
        {
            case GrowthTargets.Skill:
                var skill = await skills.RollbackAsync(new RollbackSkillCommand(requestId, proposal.TargetId, activated, predecessor, notes), cancellationToken);
                return skill.Succeeded ? new Applied(skill.Value!.Version, null) : Failed(skill);
            case GrowthTargets.Agent:
                TeamVersion current;
                AgentProfileSnapshot? previous;
                await using (var session = await database.ReadAsync(cancellationToken))
                {
                    current = await agents.CurrentAsync(session);
                    previous = (await agents.PinnedAsync(session, predecessor.ToString(CultureInfo.InvariantCulture))).Agents.FirstOrDefault(agent => agent.Id == proposal.TargetId);
                }

                if (previous is null)
                {
                    return new Applied(0, new ApplyError(ControlErrorKind.NotFound, $"Team version {predecessor} has no Agent '{proposal.TargetId}'.", []));
                }

                var team = await agents.SaveAsync(new SaveTeamCommand(requestId, activated, notes, Replace(current, previous)), cancellationToken);
                return team.Succeeded ? new Applied(team.Value!.Version, null) : Failed(team);
            default:
                var flow = await flows.RollbackAsync(new RollbackFlowCommand(requestId, activated, predecessor, notes), Staffed(), cancellationToken);
                return flow.Succeeded ? new Applied(flow.Value!.Revision, null) : Failed(flow);
        }
    }

    private Task<VersionResult<ProposalRecord>> TransitionAsync(
        string proposalId,
        ProposalActionCommand command,
        string commandName,
        IReadOnlyList<ProposalStatus> allowed,
        Func<DbSession, ProposalRecord, Task<(ProposalStatus Status, string Message)>> apply,
        CancellationToken cancellationToken) =>
        Receipts.OnceAsync(database, clock, command.RequestId, commandName, new { proposalId, command = command with { RequestId = string.Empty } }, async session =>
        {
            var proposal = await GetAsync(session, proposalId);
            if (proposal is null)
            {
                return NotFound(proposalId);
            }

            if (!allowed.Contains(proposal.Status))
            {
                return VersionResult.Fail<ProposalRecord>(ControlErrorKind.NotAllowed, $"This proposal is {Describe(proposal.Status)}; that step is not possible now.");
            }

            if (proposal.Revision != command.ExpectedRevision)
            {
                return Stale(proposal);
            }

            var (status, message) = await apply(session, proposal);
            await UpdateStatusAsync(session, proposal.Id, status, command.Note);
            return VersionResult.Ok<ProposalRecord>((await GetAsync(session, proposal.Id))!, message);
        }, cancellationToken);

    private async Task<VersionResult<ProposalRecord>> FinishAsync(ProposalRecord proposal, ProposalStatus status, string message, Func<DbSession, Task> update, CancellationToken cancellationToken)
    {
        await using var session = await database.BeginAsync(cancellationToken);
        await update(session);
        await UpdateStatusAsync(session, proposal.Id, status, null);
        var saved = (await GetAsync(session, proposal.Id))!;
        await session.CommitAsync();
        return VersionResult.Ok<ProposalRecord>(saved, message);
    }

    private Task<int> UpdateStatusAsync(DbSession session, string id, ProposalStatus status, string? note) =>
        session.ExecuteAsync(
            "UPDATE growth_proposals SET status = @Status, note = COALESCE(@Note, note), revision = revision + 1, updated_at = @Now WHERE id = @Id",
            new { Id = id, Status = status.ToString(), Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(), Now = clock.GetUtcNow() });

    private async Task<ProposalRecord?> ReadAsync(string id, CancellationToken cancellationToken)
    {
        await using var session = await database.ReadAsync(cancellationToken);
        return await GetAsync(session, id);
    }

    private HashSet<string> Staffed() => agents.Latest.Agents.Select(agent => agent.RoleKey).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static List<AgentProfileSnapshot> Replace(TeamVersion team, AgentProfileSnapshot agent) =>
        team.Agents.Select(candidate => candidate.Id == agent.Id ? agent : candidate).ToList();

    private static string AgentText(AgentProfileSnapshot agent) => EngineJson.Serialize(agent with { ProfileVersion = string.Empty });

    private static string Describe(ProposalStatus status) => status switch
    {
        ProposalStatus.EvaluationFailed => "evaluation failed",
        ProposalStatus.RolledBack => "rolled back",
        _ => status.ToString().ToLowerInvariant(),
    };

    private static Applied Failed<T>(VersionResult<T> result)
        where T : class =>
        new(0, new ApplyError(result.Error ?? ControlErrorKind.Invalid, result.Message, result.Problems));

    private static VersionResult<ProposalRecord> NotFound(string id) => VersionResult.Fail<ProposalRecord>(ControlErrorKind.NotFound, $"Proposal '{id}' was not found.");

    private static VersionResult<ProposalRecord> Stale(ProposalRecord proposal) =>
        VersionResult.Fail<ProposalRecord>(ControlErrorKind.Conflict, $"The proposal changed since you loaded it (now revision {proposal.Revision}). Refresh and try again.");

    private static ProposalRecord Map(SqliteDataReader reader) => new(
        reader.Required("id"),
        reader.Required("target_kind"),
        reader.Required("target_id"),
        reader.Number("base_version"),
        reader.Required("title"),
        reader.Required("evidence"),
        reader.Text("signal_key"),
        EngineJson.Deserialize<ProposalChange>(reader.Required("change_json"))!,
        EngineJson.Deserialize<List<string>>(reader.Required("rubric_json")) ?? [],
        reader.Enum<ProposalStatus>("status"),
        EngineJson.Deserialize<ProposalEvaluation>(reader.Text("evaluation_json")),
        reader.Text("approved_by"),
        OptionalTime(reader, "approved_at"),
        OptionalLong(reader, "predecessor_version"),
        OptionalLong(reader, "activated_version"),
        OptionalTime(reader, "activated_at"),
        OptionalTime(reader, "rolled_back_at"),
        reader.Text("note"),
        reader.Number("revision"),
        reader.Required("created_by"),
        reader.Time("created_at"));

    private static long? OptionalLong(SqliteDataReader reader, string column) => reader.IsDBNull(reader.GetOrdinal(column)) ? null : reader.Number(column);

    private static DateTimeOffset? OptionalTime(SqliteDataReader reader, string column) => reader.IsDBNull(reader.GetOrdinal(column)) ? null : reader.Time(column);

    private sealed record ApplyError(ControlErrorKind Kind, string Message, IReadOnlyList<string> Problems);

    private sealed record Applied(long Version, ApplyError? Error);
}

internal sealed class ProposalEvaluator(Growth growth, IProposalJudge judge, IAgents agents, ISkills skills, TimeProvider clock)
    : JobHandler<ProposalEvaluator.Input, EvaluationReply>
{
    public override string Kind => Growth.JobKind;

    protected override async Task<Input?> PrepareAsync(DbSession session, Job job)
    {
        var proposal = await Growth.GetAsync(session, job.RefId);
        if (proposal is null || proposal.Status != ProposalStatus.Evaluating)
        {
            return null;
        }

        var texts = await growth.CompareTextsAsync(session, proposal);
        var teamLead = (await agents.CurrentAsync(session)).FindByRole(RoleKeys.TeamLead);
        var current = (await skills.CurrentAsync(session)).ToDictionary(skill => skill.SkillId, StringComparer.Ordinal);
        IReadOnlyList<SkillSnapshot> snapshots = teamLead is null
            ? []
            : teamLead.Skills.Where(current.ContainsKey).Select(id => new SkillSnapshot(id, current[id].Version.ToString(CultureInfo.InvariantCulture), current[id].Instructions)).ToList();
        return new Input(proposal.Id, texts is null ? null : new EvaluationRequest(proposal.Id, texts.Value.Target, proposal.Evidence, texts.Value.Before, texts.Value.After, proposal.Rubric, teamLead, snapshots));
    }

    protected override Task<EvaluationReply> ExecuteAsync(Input input, CancellationToken cancellationToken) =>
        input.Request is null
            ? Task.FromResult(new EvaluationReply(null, "The proposal's base version could not be found to compare against.", []))
            : judge.CompareAsync(input.Request, cancellationToken);

    protected override Task CompleteAsync(DbSession session, Job job, Input input, EvaluationReply output) =>
        growth.RecordEvaluationAsync(session, input.ProposalId, new ProposalEvaluation(
            output.Result,
            output.Result is null ? output.Error ?? "The evaluation failed." : null,
            output.Usage.Sum(usage => usage.InputTokens ?? 0),
            output.Usage.Sum(usage => usage.OutputTokens ?? 0),
            clock.GetUtcNow()));

    public override Task AbandonAsync(DbSession session, Job job, string reason) =>
        growth.RecordEvaluationAsync(session, job.RefId, new ProposalEvaluation(null, reason, 0, 0, clock.GetUtcNow()));

    internal sealed record Input(string ProposalId, EvaluationRequest? Request);
}
