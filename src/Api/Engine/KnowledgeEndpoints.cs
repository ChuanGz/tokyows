using TokyoWS.Engine.Modules.Knowledge.Contract;

namespace TokyoWS.Api.Engine;

internal static class KnowledgeEndpoints
{
    public static void MapKnowledgeEndpoints(this WebApplication app)
    {
        var knowledgeGroup = app.Feature("/api/knowledge", "Knowledge");
        knowledgeGroup.MapGet("/sources", (IKnowledge knowledge) => Results.Ok(knowledge.Sources));

        knowledgeGroup.MapGet("", async (string q, int? limit, IKnowledge knowledge, CancellationToken cancellationToken) =>
            string.IsNullOrWhiteSpace(q)
                ? Results.BadRequest(new { Message = "A query is required." })
                : Results.Ok(await knowledge.SearchAsync(q.Trim(), Math.Clamp(limit ?? 10, 1, 50), cancellationToken)));
    }
}
