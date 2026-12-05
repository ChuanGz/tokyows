using TokyoWS.Connectors.Contract;
using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Work.Contract;

public enum RefinementState
{
    Queued,
    Completed,
    Failed,
}

public sealed record ResearchNote(string Provenance, IReadOnlyList<string> Sources, string? Reason)
{
    public const string Searched = "searched";
    public const string Unavailable = "unavailable";
}

public sealed record RefinementRecord(
    string Id,
    string Source,
    string IssueKey,
    string Model,
    string Effort,
    RefinementState State,
    string? Verdict,
    RefinementReport? Report,
    ResearchNote? Research,
    string? Error,
    long? DurationMs,
    DateTimeOffset CreatedAt);

public sealed record RequestRefinementCommand(string RequestId, string Source, IReadOnlyList<string> IssueKeys, string? Model = null, string? Effort = null);

public sealed record DropPlanEntry(string IssueKey, string? Assignee, DateOnly? Start, DateOnly? End, IReadOnlyList<string> DependsOn, string? Note);

public sealed record DropPlan(string SprintKey, long Revision, DateTimeOffset? UpdatedAt, string? Actor, IReadOnlyList<DropPlanEntry> Entries);

public sealed record SaveDropPlanCommand(string RequestId, long ExpectedRevision, IReadOnlyList<DropPlanEntry> Entries);

public sealed record SprintsView(IReadOnlyList<Sprint> Sprints, IReadOnlyList<string> Unavailable);

public sealed record PlanWarning(string IssueKey, string Kind, string Message);

public sealed record SprintBoard(
    Sprint Sprint,
    IReadOnlyList<SprintIssue> Issues,
    IReadOnlyList<RefinementRecord> Refinements,
    DropPlan Plan,
    IReadOnlyList<string> StartOrder,
    IReadOnlyList<PlanWarning> Warnings);

public interface IWork
{
    Task<SprintsView> SprintsAsync(CancellationToken cancellationToken);

    Task<VersionResult<SprintBoard>> BoardAsync(string sprintKey, CancellationToken cancellationToken);

    Task<VersionResult<IReadOnlyList<RefinementRecord>>> RequestRefinementsAsync(RequestRefinementCommand command, CancellationToken cancellationToken);

    Task<IReadOnlyList<RefinementRecord>> RefinementsAsync(DbSession session, string issueKey);

    Task<VersionResult<DropPlan>> SaveDropPlanAsync(string sprintKey, SaveDropPlanCommand command, CancellationToken cancellationToken);
}
