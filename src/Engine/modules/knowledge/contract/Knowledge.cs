using TokyoWS.Connectors.Contract;

namespace TokyoWS.Engine.Modules.Knowledge.Contract;

public sealed record SourceFailure(string Source, ConnectorErrorKind Kind, string Message);

public sealed record KnowledgeSearch(string Query, IReadOnlyList<KnowledgeHit> Hits, IReadOnlyList<SourceFailure> Failures);

public interface IKnowledge
{
    IReadOnlyList<string> Sources { get; }

    Task<KnowledgeSearch> SearchAsync(string query, int limitPerSource, CancellationToken cancellationToken);
}
