namespace TokyoWS.Runtime.Modules.Sandbox.Contract;

public sealed record CommandSpec(
    string Executable,
    IReadOnlyList<string> Arguments,
    string WorkingDirectory,
    IReadOnlyList<string> AllowedCommands,
    TimeSpan? Timeout = null);

public sealed record CommandOutcome(bool Allowed, int ExitCode, string Output, string Error, TimeSpan Duration, bool TimedOut, string? Refusal)
{
    public bool Succeeded => Allowed && !TimedOut && ExitCode == 0 && Refusal is null;
}

public interface ISandbox
{
    string Root { get; }

    bool IsInside(string path);

    IReadOnlyDictionary<string, string?> ScrubbedEnvironment();

    Task<CommandOutcome> RunAsync(CommandSpec spec, CancellationToken cancellationToken);
}
