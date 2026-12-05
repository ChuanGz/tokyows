using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Modules.Crew.Contract;
using TokyoWS.Engine.Modules.Flows.Contract;
using TokyoWS.Engine.Modules.Skills.Contract;

namespace TokyoWS.Api.Engine;

internal static class ConfigEndpoints
{
    public static void MapConfigEndpoints(this WebApplication app)
    {
        var skills = app.Feature("/api/skills", "Skills");

        skills.MapGet("/", async (Database database, ISkills store, IAgents agents, CancellationToken cancellationToken) =>
        {
            await using var session = await database.ReadAsync(cancellationToken);
            var team = agents.Latest;
            return Results.Ok((await store.CurrentAsync(session)).Select(skill => new
            {
                Skill = skill,
                UsedBy = team.Agents.Where(agent => agent.Skills.Contains(skill.SkillId)).Select(agent => agent.Label).ToList(),
            }));
        });

        skills.MapGet("/{skillId}/history", async (string skillId, Database database, ISkills store, CancellationToken cancellationToken) =>
        {
            await using var session = await database.ReadAsync(cancellationToken);
            return Results.Ok(await store.HistoryAsync(session, skillId));
        });

        skills.MapPut("/{skillId}", async (string skillId, SaveSkillCommand command, ISkills store, CancellationToken cancellationToken) =>
            VersionHttp.ToHttp(await store.SaveAsync(command with { SkillId = skillId }, cancellationToken)));

        skills.MapPost("/{skillId}/rollback", async (string skillId, RollbackSkillCommand command, ISkills store, CancellationToken cancellationToken) =>
            VersionHttp.ToHttp(await store.RollbackAsync(command with { SkillId = skillId }, cancellationToken)));

        var flow = app.Feature("/api/flow", "Flow");

        flow.MapGet("/", async (Database database, IFlows flows, CancellationToken cancellationToken) =>
        {
            await using var session = await database.ReadAsync(cancellationToken);
            return Results.Ok(await flows.ViewAsync(session));
        });

        flow.MapPost("/validate", (FlowDefinition definition, IFlows flows, IAgents agents) =>
            Results.Ok(flows.Validate(definition, Staffed(agents))));

        flow.MapPut("/", async (ActivateFlowCommand command, IFlows flows, IAgents agents, CancellationToken cancellationToken) =>
            VersionHttp.ToHttp(await flows.ActivateAsync(command, Staffed(agents), cancellationToken)));

        flow.MapPost("/rollback", async (RollbackFlowCommand command, IFlows flows, IAgents agents, CancellationToken cancellationToken) =>
            VersionHttp.ToHttp(await flows.RollbackAsync(command, Staffed(agents), cancellationToken)));
    }

    private static HashSet<string> Staffed(IAgents agents) =>
        agents.Latest.Agents.Select(agent => agent.RoleKey).ToHashSet(StringComparer.OrdinalIgnoreCase);
}
