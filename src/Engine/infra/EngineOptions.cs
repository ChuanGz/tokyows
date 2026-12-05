namespace TokyoWS.Engine.Infra;

public sealed class EngineOptions
{
    public required string DatabasePath { get; init; }

    public required string FlowFile { get; init; }

    public string? DomainRulesFile { get; init; }

    public required string OperatorName { get; init; }

    public required string OperatorRole { get; init; }

    public string OperatorLabel => string.IsNullOrWhiteSpace(OperatorName) ? OperatorRole : $"{OperatorName} · {OperatorRole}";

    public IReadOnlyDictionary<string, string> RepositoryBySource { get; init; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyDictionary<string, Dictionary<string, string>> RepositoryByItem { get; init; } = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

    public string? RepositoryFor(string source, string key) =>
        RepositoryByItem.GetValueOrDefault(source)?.GetValueOrDefault(key) ?? RepositoryBySource.GetValueOrDefault(source);

    public int Workers { get; init; } = 2;

    public int ErrorRetries { get; init; } = 2;

    public string? NotificationChannel { get; init; }

    public int AnalysisKnowledgeHits { get; init; } = 5;

    public string? ReportsDirectory { get; init; }

    public string? OperatorToken { get; init; }

    public StandInOptions? StandIn { get; init; }
}

public sealed class StandInOptions
{
    public required string Provider { get; init; }

    public required string Model { get; init; }

    public required string Effort { get; init; }

    public required string KnowledgeDirectory { get; init; }

    public bool Apply { get; init; } = true;

    public bool AllowDecisionAutoApply { get; init; } = true;

    public string Label { get; init; } = "Operator stand-in";
}
