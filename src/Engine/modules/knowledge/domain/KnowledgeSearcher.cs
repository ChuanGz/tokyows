using TokyoWS.Connectors.Contract;
using TokyoWS.Engine.Modules.Knowledge.Contract;

namespace TokyoWS.Engine.Modules.Knowledge.Domain;

internal sealed class KnowledgeSearcher(IEnumerable<IKnowledgeSource> sources) : IKnowledge
{
    private readonly IReadOnlyList<IKnowledgeSource> sources = sources.ToList();

    public IReadOnlyList<string> Sources => sources.Select(source => source.Source).ToList();

    public async Task<KnowledgeSearch> SearchAsync(string query, int limitPerSource, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return new KnowledgeSearch(query, [], []);
        }

        var results = await Task.WhenAll(sources.Select(source => SearchOneAsync(source, query, limitPerSource, cancellationToken)));
        var hits = results.SelectMany(result => result.Value ?? []).ToList();
        var failures = results
            .Where(result => !result.IsSuccess)
            .Select(result => new SourceFailure(result.Error!.Connector, result.Error.Kind, result.Error.Message))
            .ToList();
        return new KnowledgeSearch(query, hits, failures);
    }

    private static async Task<ConnectorResult<IReadOnlyList<KnowledgeHit>>> SearchOneAsync(IKnowledgeSource source, string query, int limit, CancellationToken cancellationToken)
    {
        try
        {
            return await source.SearchAsync(query, limit, cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or IOException)
        {
            return ConnectorResult.Fail<IReadOnlyList<KnowledgeHit>>(source.Source, ConnectorErrorKind.Unavailable, exception.Message);
        }
    }
}
