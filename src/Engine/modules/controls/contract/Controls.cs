using TokyoWS.Engine.Kernel;

namespace TokyoWS.Engine.Modules.Controls.Contract;

public static class ControlActions
{
    public const string Approve = "approve";

    public const string Reject = "reject";

    public const string Decide = "decide";
    public const string Cancel = "cancel";
    public const string Resume = "resume";
    public const string ResolveAlert = "resolve-alert";

    public const string AdviceFeedback = "advice-feedback";

    public static readonly IReadOnlySet<string> All = new HashSet<string>([Approve, Reject, Decide, Cancel, Resume, ResolveAlert, AdviceFeedback], StringComparer.Ordinal);
}

public sealed record StartRunCommand(string Source, string Key, string RequestId, string? RepositoryKey = null);

public sealed record RunControlCommand(
    string Action,
    long ExpectedRevision,
    string RequestId,
    string? TargetId = null,
    string? Choice = null,
    string? Note = null,
    string? ReworkTarget = null);

public interface IControls
{
    Task<ControlResult> StartRunAsync(StartRunCommand command, CancellationToken cancellationToken);

    Task<ControlResult> ApplyAsync(string runId, RunControlCommand command, CancellationToken cancellationToken);
}
