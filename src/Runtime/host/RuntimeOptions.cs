namespace TokyoWS.Runtime.Host;

public sealed class RuntimeOptions
{
    public required string RootDirectory { get; init; }

    public required string TeamJson { get; init; }

    public IReadOnlyDictionary<string, string> Skills { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

    public required string ScratchDirectory { get; init; }

    public required string SandboxRoot { get; init; }

    public IReadOnlyList<string> DirectCheckoutPaths { get; init; } = [];

    public bool UseScriptedProfiles { get; init; }

    public TimeSpan CommandTimeout { get; init; } = TimeSpan.FromMinutes(15);

    public TimeSpan AttemptTimeout { get; init; } = TimeSpan.FromMinutes(40);

    public IReadOnlyDictionary<string, IReadOnlyList<string>> QuotaCommands { get; init; } = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);

    public TimeSpan QuotaCacheTtl { get; init; } = TimeSpan.FromMinutes(5);
}
