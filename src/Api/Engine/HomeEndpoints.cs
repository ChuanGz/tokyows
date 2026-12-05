using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Modules.Crew.Contract;
using TokyoWS.Engine.Modules.Doctor.Contract;
using TokyoWS.Engine.Modules.Flows.Contract;
using TokyoWS.Engine.Modules.Overview.Contract;
using TokyoWS.Engine.Modules.Runs.Contract;
using TokyoWS.Engine.Modules.Stages.Contract;
using TokyoWS.Engine.Modules.Usage.Contract;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Api.Engine;

internal static class HomeEndpoints
{
    public static void MapHomeEndpoints(this WebApplication app)
    {
        var api = app.MapGroup("/api");

        api.MapGet("/health", async (WorkspaceSettings settings, Database database, IFlows flows, IAgents agents, IProviderPool providers, CancellationToken cancellationToken) =>
        {
            await using var session = await database.ReadAsync(cancellationToken);
            var team = await agents.CurrentAsync(session);
            var teamProblems = (await agents.ProblemsAsync(session, team.Agents)).Select(problem => new RuntimeProblem("team", problem)).ToList();
            teamProblems.AddRange(await TeamEndpoints.UnavailableProvidersAsync(team, providers, cancellationToken));
            var integrations = settings.Integrations;
            return Results.Ok(new
            {
                Status = flows.Problems.Count == 0 && teamProblems.Count == 0 ? "ready" : "degraded",
                Workspace = settings.WorkspaceId,
                Operator = settings.Engine.OperatorLabel,
                FlowProblems = flows.Problems,
                TeamProblems = teamProblems,
                Integrations = new
                {
                    Jira = integrations.Jira.Enabled,
                    Confluence = integrations.Confluence.Enabled,
                    Bitbucket = integrations.Bitbucket.Enabled,
                    Webex = integrations.Webex.Enabled,
                },
            });
        });

        var overviewGroup = app.Feature("/api/overview", "Home", "Office");
        overviewGroup.MapGet("", async (Database database, IOverview overview, CancellationToken cancellationToken) =>
        {
            await using var session = await database.ReadAsync(cancellationToken);
            return Results.Ok(await overview.GetAsync(session));
        });

        overviewGroup.MapGet("/benchmarks", async (Database database, IRuns runsStore, IStages stagesStore, IUsage usageStore, TimeProvider clock, CancellationToken cancellationToken) =>
        {
            await using var session = await database.ReadAsync(cancellationToken);
            var runs = await runsStore.ListAsync(session, new RunFilter(null, 200));
            var rows = new List<(string Category, RunRecord Run, int Reworks, long Tokens, decimal Cost, double DurationSeconds)>();
            foreach (var run in runs)
            {
                var attempts = await stagesStore.AttemptsAsync(session, run.Id);
                var usage = await usageStore.SummarizeAsync(session, run.Id);
                var reworks = attempts.Count(attempt => attempt.Trigger == Triggers.Rework);
                var analyze = attempts.LastOrDefault(attempt => attempt.StageKey == "analyze");
                var category = analyze?.Result?.RecommendedPath?.ToString().ToLowerInvariant() ?? "standard";
                var end = run.CompletedAt ?? run.UpdatedAt;
                var durationSeconds = Math.Max(0, (end - run.CreatedAt).TotalSeconds);
                rows.Add((category, run, reworks, usage.Total.InputTokens + usage.Total.OutputTokens, usage.Total.CostUsd ?? 0m, durationSeconds));
            }

            var byCategory = rows
                .GroupBy(row => row.Category, StringComparer.OrdinalIgnoreCase)
                .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase)
                .Select(group => new BenchmarkCategoryMetrics(
                    group.Key,
                    group.Count(),
                    group.Count(row => row.Run.State == RunState.Done),
                    group.Count(row => row.Run.State == RunState.Blocked),
                    group.Sum(row => row.Reworks),
                    group.Sum(row => row.Tokens),
                    group.Sum(row => row.Cost),
                    Math.Round(group.Average(row => row.DurationSeconds), 1)))
                .ToList();

            return Results.Ok(new BenchmarkSummary(runs.Count, byCategory, clock.GetUtcNow()));
        });

        app.Feature("/api/doctor", "Settings").MapGet("", (IDoctor doctor) => Results.Ok(doctor.Run()));
    }
}
