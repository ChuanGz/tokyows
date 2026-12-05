using TokyoWS.Engine.Infra;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Flows.Contract;

public sealed record FlowLimits(
    int FailuresBeforeGuidance,
    int AttemptsAfterGuidance,
    int MaxReworksPerRun,
    int UpstreamAlertThreshold,
    long? MaxTokensPerStage = null,
    long? MaxTokensPerRun = null,
    decimal? MaxCostUsdPerRun = null,
    int? StuckFailureThreshold = null);

public sealed record StageDefinition(
    int Number,
    string Key,
    string Name,
    string? OwnerRole,
    IReadOnlyDictionary<string, string> Assignments,
    OutputKind OutputKind,
    string Goal,
    string Purpose,
    string ExpectedOutput,
    bool NeedsWorkspace,
    string? GateAfter,
    IReadOnlyList<string> ReworkTargets)
{
    public bool HasAssignments => Assignments.Count > 0;

    public string Label => $"{Number} · {Name}";
}

public sealed record FlowDefinition(string Key, string Name, string Description, string Version, IReadOnlyList<StageDefinition> Stages, FlowLimits Limits)
{
    public StageDefinition First => Stages[0];

    public StageDefinition Stage(string key) =>
        Stages.FirstOrDefault(stage => stage.Key == key) ?? throw new InvalidOperationException($"Flow '{Key}' has no stage '{key}'.");

    public StageDefinition? Next(string key)
    {
        var index = Stages.ToList().FindIndex(stage => stage.Key == key);
        return index >= 0 && index + 1 < Stages.Count ? Stages[index + 1] : null;
    }

    public bool IsBefore(string candidate, string current)
    {
        var stages = Stages.Select(stage => stage.Key).ToList();
        var candidateIndex = stages.IndexOf(candidate);
        return candidateIndex >= 0 && candidateIndex < stages.IndexOf(current);
    }
}

public sealed record FlowProblem(string Subject, string Message);

public sealed record FlowRevision(long Revision, string Version, string FlowKey, DateTimeOffset CreatedAt, string Actor, string? Notes, long? RolledBackFrom);

public sealed record FlowView(FlowDefinition Active, IReadOnlyList<FlowProblem> Problems, long Revision, IReadOnlyList<FlowRevision> History);

public sealed record ActivateFlowCommand(string RequestId, long ExpectedRevision, FlowDefinition Definition, string? Notes);

public sealed record RollbackFlowCommand(string RequestId, long ExpectedRevision, long ToRevision, string? Notes);

public interface IFlows
{
    FlowDefinition Active { get; }

    IReadOnlyList<FlowProblem> Problems { get; }

    FlowDefinition ForVersion(string version);

    Task RecordActiveVersionAsync(DbSession session);

    Task<FlowView> ViewAsync(DbSession session);

    IReadOnlyList<FlowProblem> Validate(FlowDefinition definition, IReadOnlySet<string> staffedRoles);

    Task<Kernel.VersionResult<FlowView>> ActivateAsync(ActivateFlowCommand command, IReadOnlySet<string> staffedRoles, CancellationToken cancellationToken);

    Task<Kernel.VersionResult<FlowView>> RollbackAsync(RollbackFlowCommand command, IReadOnlySet<string> staffedRoles, CancellationToken cancellationToken);
}
