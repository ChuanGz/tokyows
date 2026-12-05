using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using TokyoWS.Connectors.Contract;
using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Alerts.Contract;
using TokyoWS.Engine.Modules.Controls.Contract;
using TokyoWS.Engine.Modules.Decisions.Contract;
using TokyoWS.Engine.Modules.Escalations.Contract;
using TokyoWS.Engine.Modules.Evidence.Contract;
using TokyoWS.Engine.Modules.Gates.Contract;
using TokyoWS.Engine.Modules.Handoffs.Contract;
using TokyoWS.Engine.Modules.Lessons.Contract;
using TokyoWS.Engine.Modules.Notifications.Contract;
using TokyoWS.Engine.Modules.Runs.Contract;
using TokyoWS.Engine.Modules.Selection.Contract;
using TokyoWS.Engine.Modules.Stages.Contract;
using TokyoWS.Engine.Modules.Timeline.Contract;
using TokyoWS.Engine.Modules.Usage.Contract;

namespace TokyoWS.Api.Engine;

internal sealed record RunDetail(
    RunRecord Run,
    IReadOnlyList<AttemptRecord> Attempts,
    IReadOnlyList<GateRecord> Gates,
    IReadOnlyList<DecisionRecord> Decisions,
    IReadOnlyList<AlertRecord> Alerts,
    IReadOnlyList<GuidanceRecord> Guidance,
    IReadOnlyList<HandoffRecord> Handoffs,
    IReadOnlyList<QuestionRecord> Questions,
    IReadOnlyList<FindingRecord> Findings,
    IReadOnlyList<NotificationRecord> Notifications,
    IReadOnlyList<LessonRecord> Lessons);

internal static class RunEndpoints
{
    public static void MapRunEndpoints(this WebApplication app)
    {
        var runs = app.Feature("/api/runs", "Runs", "Office");

        runs.MapGet("/", async (Database database, IRuns store, RunState? state, int? limit, CancellationToken cancellationToken) =>
        {
            await using var session = await database.ReadAsync(cancellationToken);
            return Results.Ok(await store.ListAsync(session, new RunFilter(state, limit ?? 50)));
        });

        runs.MapPost("/", async (StartRunCommand command, IControls controls, CancellationToken cancellationToken) =>
            ToHttp(await controls.StartRunAsync(command, cancellationToken), created: true));

        runs.MapGet("/{runId}", async (string runId, Database database, IServiceProvider services, CancellationToken cancellationToken) =>
        {
            await using var session = await database.ReadAsync(cancellationToken);
            var run = await services.GetRequiredService<IRuns>().GetAsync(session, runId);
            if (run is null)
            {
                return Results.NotFound();
            }

            return Results.Ok(new RunDetail(
                run,
                await services.GetRequiredService<IStages>().AttemptsAsync(session, runId),
                await services.GetRequiredService<IGates>().ForRunAsync(session, runId),
                await services.GetRequiredService<IDecisions>().ForRunAsync(session, runId),
                await services.GetRequiredService<IAlerts>().ForRunAsync(session, runId),
                await services.GetRequiredService<IEscalations>().ForRunAsync(session, runId),
                await services.GetRequiredService<IHandoffs>().ForRunAsync(session, runId),
                await services.GetRequiredService<IHandoffs>().QuestionsAsync(session, runId),
                await services.GetRequiredService<IEvidence>().FindingsAsync(session, runId),
                await services.GetRequiredService<INotifications>().ForRunAsync(session, runId),
                await services.GetRequiredService<ILessons>().ForRunAsync(session, runId)));
        });

        runs.MapGet("/{runId}/timeline", async (string runId, long? after, Database database, ITimeline timeline, CancellationToken cancellationToken) =>
        {
            await using var session = await database.ReadAsync(cancellationToken);
            return Results.Ok(await timeline.ForRunAsync(session, runId, after ?? 0));
        });

        runs.MapGet("/{runId}/evidence", async (string runId, Database database, IEvidence evidence, CancellationToken cancellationToken) =>
        {
            await using var session = await database.ReadAsync(cancellationToken);
            return Results.Ok(await evidence.ListAsync(session, runId));
        });

        runs.MapGet("/{runId}/usage", async (string runId, Database database, IUsage usage, CancellationToken cancellationToken) =>
        {
            await using var session = await database.ReadAsync(cancellationToken);
            return Results.Ok(await usage.SummarizeAsync(session, runId));
        });

        runs.MapGet("/{runId}/selections", async (string runId, Database database, ISelection selection, CancellationToken cancellationToken) =>
        {
            await using var session = await database.ReadAsync(cancellationToken);
            return Results.Ok(await selection.ForRunAsync(session, runId));
        });

        runs.MapGet("/{runId}/reports", async (string runId, Database database, IRuns runsStore, EngineOptions options, CancellationToken cancellationToken) =>
        {
            await using var session = await database.ReadAsync(cancellationToken);
            var run = await runsStore.GetAsync(session, runId);
            if (run is null)
            {
                return Results.NotFound();
            }

            return Results.Ok(ReadStageReports(options.ReportsDirectory, run.WorkItem.Reference.Key));
        });

        runs.MapPost("/{runId}/open-workspace", async (string runId, OpenWorkspaceRequest body, Database database, IRuns runsStore, IWorkspaceOpener opener, CancellationToken cancellationToken) =>
        {
            await using var session = await database.ReadAsync(cancellationToken);
            var run = await runsStore.GetAsync(session, runId);
            if (run is null)
            {
                return Results.NotFound();
            }

            if (string.IsNullOrWhiteSpace(run.WorkspacePath))
            {
                return Results.BadRequest(new { error = "This run has no local workspace path." });
            }

            var target = body.Target?.ToLowerInvariant() switch
            {
                "vscode" => WorkspaceOpenTarget.VsCode,
                "explorer" => WorkspaceOpenTarget.Explorer,
                _ => (WorkspaceOpenTarget?)null,
            };
            if (target is null)
            {
                return Results.BadRequest(new { error = "Target must be 'vscode' or 'explorer'." });
            }

            var result = opener.Open(run.WorkspacePath, target.Value);
            if (!result.Allowed)
            {
                return Results.Json(result, statusCode: StatusCodes.Status403Forbidden);
            }

            return result.Launched
                ? Results.Ok(result)
                : Results.Json(result, statusCode: StatusCodes.Status500InternalServerError);
        });

        runs.MapPost("/{runId}/controls", async (string runId, RunControlCommand command, HttpContext http, EngineOptions options, IControls controls, CancellationToken cancellationToken) =>
        {
            if (IsBindingHumanAction(command.Action) && !IsAuthorizedOperator(http, options.OperatorToken))
            {
                return Results.Unauthorized();
            }

            return ToHttp(await controls.ApplyAsync(runId, command, cancellationToken), created: false);
        });
    }

    private static bool IsBindingHumanAction(string action) =>
        action is ControlActions.Approve or ControlActions.Reject or ControlActions.Decide;

    private static bool IsAuthorizedOperator(HttpContext http, string? expectedToken)
    {
        if (string.IsNullOrWhiteSpace(expectedToken))
        {
            return true;
        }

        var supplied = http.Request.Headers["X-TokyoWS-Operator-Token"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(supplied))
        {
            var authorization = http.Request.Headers.Authorization.FirstOrDefault();
            if (authorization is not null && authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                supplied = authorization["Bearer ".Length..].Trim();
            }
        }

        if (string.IsNullOrWhiteSpace(supplied))
        {
            return false;
        }

        var expectedBytes = Encoding.UTF8.GetBytes(expectedToken);
        var suppliedBytes = Encoding.UTF8.GetBytes(supplied);
        return expectedBytes.Length == suppliedBytes.Length && CryptographicOperations.FixedTimeEquals(expectedBytes, suppliedBytes);
    }

    private static IResult ToHttp(ControlResult result, bool created) => result.Error switch
    {
        null when created => Results.Created($"/api/runs/{result.RunId}", result),
        null => Results.Ok(result),
        ControlErrorKind.NotFound => Results.NotFound(result),
        ControlErrorKind.Conflict or ControlErrorKind.NotAllowed => Results.Conflict(result),
        ControlErrorKind.Unavailable => Results.Json(result, statusCode: StatusCodes.Status503ServiceUnavailable),
        _ => Results.BadRequest(result),
    };

    private static List<StageReportEntry> ReadStageReports(string? reportsRoot, string ticketKey)
    {
        if (string.IsNullOrWhiteSpace(reportsRoot))
        {
            return [];
        }

        var rootFull = Path.GetFullPath(reportsRoot);
        var ticketSegment = Regex.Replace((ticketKey ?? "unknown").Trim(), "[^a-zA-Z0-9._-]+", "-", RegexOptions.None, TimeSpan.FromSeconds(1)).Trim('-', '.');
        if (string.IsNullOrWhiteSpace(ticketSegment))
        {
            return [];
        }

        var ticketDir = Path.GetFullPath(Path.Combine(rootFull, ticketSegment));
        var rootPrefix = Path.TrimEndingDirectorySeparator(rootFull) + Path.DirectorySeparatorChar;
        if (!ticketDir.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase) || !Directory.Exists(ticketDir))
        {
            return [];
        }

        return Directory.EnumerateFiles(ticketDir, "*.md", SearchOption.TopDirectoryOnly)
            .OrderBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase)
            .Select(path =>
            {
                var name = Path.GetFileName(path);
                var stagePrefix = name.StartsWith("A-", StringComparison.OrdinalIgnoreCase) ? "A"
                    : name.StartsWith("D-", StringComparison.OrdinalIgnoreCase) ? "D"
                    : "Other";
                return new StageReportEntry(name, stagePrefix, File.ReadAllText(path), new DateTimeOffset(File.GetLastWriteTimeUtc(path), TimeSpan.Zero));
            })
            .ToList();
    }
}

internal sealed record OpenWorkspaceRequest(string Target);

internal sealed record StageReportEntry(string FileName, string StagePrefix, string Content, DateTimeOffset UpdatedAt);
