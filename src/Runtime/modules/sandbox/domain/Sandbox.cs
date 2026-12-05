using System.Collections;
using TokyoWS.Runtime.Host;
using TokyoWS.Runtime.Kernel;
using TokyoWS.Runtime.Modules.Sandbox.Contract;

namespace TokyoWS.Runtime.Modules.Sandbox.Domain;

internal sealed class Sandbox(RuntimeOptions options, IProcessRunner processes) : ISandbox
{
    private static readonly string[] SecretMarkers = ["TOKEN", "SECRET", "PASSWORD", "PASSWD", "CREDENTIAL", "APIKEY", "API_KEY", "PRIVATE_KEY"];

    private static readonly string[] ProviderAuthVariables = ["ANTHROPIC_API_KEY", "OPENAI_API_KEY", "GEMINI_API_KEY", "CODEX_API_KEY"];

    public string Root { get; } = Path.GetFullPath(options.SandboxRoot);

    public bool IsInside(string path)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var comparison = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        if (options.DirectCheckoutPaths.Contains(full, comparison))
        {
            return true;
        }
        var root = Root.EndsWith(Path.DirectorySeparatorChar) ? Root : Root + Path.DirectorySeparatorChar;
        return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) || string.Equals(full, Root, StringComparison.OrdinalIgnoreCase);
    }

    public IReadOnlyDictionary<string, string?> ScrubbedEnvironment()
    {
        var overrides = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            var name = (string)entry.Key;
            if (IsSecretName(name) && !ProviderAuthVariables.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                overrides[name] = null;
            }
        }

        return overrides;
    }

    public static bool IsSecretName(string name)
    {
        var upper = name.ToUpperInvariant();
        return SecretMarkers.Any(marker => upper.Contains(marker, StringComparison.Ordinal)) || upper.StartsWith("TOKYOWS_", StringComparison.Ordinal);
    }

    public async Task<CommandOutcome> RunAsync(CommandSpec spec, CancellationToken cancellationToken)
    {
        if (!IsInside(spec.WorkingDirectory))
        {
            return Refuse($"Working directory '{spec.WorkingDirectory}' is outside the sandbox root.");
        }

        var commandLine = string.Join(' ', new[] { Path.GetFileNameWithoutExtension(spec.Executable) }.Concat(spec.Arguments));
        if (!IsAllowed(commandLine, spec.AllowedCommands))
        {
            return Refuse($"Command '{commandLine}' is not in the allowed commands.");
        }

        var outcome = await processes.RunAsync(
            new ProcessSpec(spec.Executable, spec.Arguments, spec.WorkingDirectory, spec.Timeout ?? options.CommandTimeout, null, ScrubbedEnvironment()),
            cancellationToken);

        if (outcome.StartError is not null)
        {
            return new CommandOutcome(true, -1, string.Empty, outcome.StartError, outcome.Duration, false, null);
        }

        return new CommandOutcome(true, outcome.ExitCode, outcome.StandardOutput, outcome.StandardError, outcome.Duration, outcome.TimedOut, null);
    }

    public static bool IsAllowed(string commandLine, IReadOnlyList<string> allowedCommands) =>
    allowedCommands.Any(prefix =>
        commandLine.Equals(prefix, StringComparison.OrdinalIgnoreCase)
        || commandLine.StartsWith(prefix + " ", StringComparison.OrdinalIgnoreCase));

    private static CommandOutcome Refuse(string reason) => new(false, -1, string.Empty, string.Empty, TimeSpan.Zero, false, reason);
}
