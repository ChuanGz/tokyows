using TokyoWS.Connectors.Confluence.Mapping;
using TokyoWS.Connectors.Contract;
using TokyoWS.Connectors.Kernel;

namespace TokyoWS.Connectors.Confluence.Client;

internal sealed class ConfluenceConnector(PlatformClient client) : IKnowledgeSource
{
    public const string Read = "read";

    public string Source => "confluence";

    public async Task<ConnectorResult<IReadOnlyList<KnowledgeHit>>> SearchAsync(string query, int limit, CancellationToken cancellationToken)
    {
        var cql = ConfluenceMapping.BuildCql(query, client.Options.Spaces);
        var response = await client.GetAsync(Read, $"rest/api/search?cql={Uri.EscapeDataString(cql)}&limit={limit}", cancellationToken);
        if (!response.IsSuccess)
        {
            return ConnectorResult.Fail<IReadOnlyList<KnowledgeHit>>(response.Error!);
        }

        IReadOnlyList<KnowledgeHit> hits = Json.Array(response.Value, "results")
            .Select(result => ConfluenceMapping.ToHit(result, client.Options.BaseUrl))
            .ToList();
        return ConnectorResult.Ok<IReadOnlyList<KnowledgeHit>>(hits);
    }
}
