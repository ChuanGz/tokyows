namespace TokyoWS.Connectors.Contract;

public sealed record KnowledgeHit(string Source, string Title, string Excerpt, string? Url, DateTimeOffset? Updated);

public interface IKnowledgeSource
{
    string Source { get; }

    Task<ConnectorResult<IReadOnlyList<KnowledgeHit>>> SearchAsync(string query, int limit, CancellationToken cancellationToken);
}
