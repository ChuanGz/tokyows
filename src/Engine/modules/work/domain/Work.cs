using System.Diagnostics;
using System.Text;
using Microsoft.Data.Sqlite;
using TokyoWS.Connectors.Contract;
using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Connections.Contract;
using TokyoWS.Engine.Modules.Crew.Contract;
using TokyoWS.Engine.Modules.Knowledge.Contract;
using TokyoWS.Engine.Modules.Pool.Contract;
using TokyoWS.Engine.Modules.Routing.Contract;
using TokyoWS.Engine.Modules.Skills.Contract;
using TokyoWS.Engine.Modules.Work.Contract;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Work.Domain;

internal sealed class Work(
    Database database,
    IJobScheduler jobs,
    IEnumerable<ISprintSource> sprintSources,
    IAgents agents,
    IPool pool,
    EngineOptions options,
    TimeProvider clock) : IWork
{
    public const string JobKind = "refinement";
    public const string RefineCommand = "request-refinements";
    public const string SaveCommand = "save-drop-plan";

    public const string JobScope = "work";

    private const int MaxTicketsPerRequest = 20;
    private const string RefinementColumns = "id, source, issue_key, model, effort, state, verdict, report_json, research_json, error, duration_ms, created_at";

    public async Task<SprintsView> SprintsAsync(CancellationToken cancellationToken)
    {
        var sprints = new List<Sprint>();
        var unavailable = new List<string>();
        foreach (var source in sprintSources)
        {
            var result = await source.SprintsAsync(cancellationToken);
            if (result.IsSuccess)
            {
                sprints.AddRange(result.Value!);
            }
            else
            {
                unavailable.Add($"{source.Source}: {result.Error!.Message}");
            }
        }

        return new SprintsView(sprints, unavailable);
    }

    public async Task<VersionResult<SprintBoard>> BoardAsync(string sprintKey, CancellationToken cancellationToken)
    {
        var loaded = await LoadSprintAsync(sprintKey, cancellationToken);
        if (loaded.Error is { } error)
        {
            return VersionResult.Fail<SprintBoard>(ToControl(error.Kind), error.Message);
        }

        var (sprint, issues) = loaded.Value!.Value;
        await using var session = await database.ReadAsync(cancellationToken);
        var plan = await PlanAsync(session, sprintKey);
        var refinements = new List<RefinementRecord>();
        foreach (var issue in issues)
        {
            var history = await RefinementsAsync(session, issue.Reference.Key);
            if (history.Count > 0)
            {
                refinements.Add(history[0]);
            }
        }

        var order = DropPlanValidator.Order(plan.Entries) ?? [];
        return VersionResult.Ok<SprintBoard>(new SprintBoard(sprint, issues, refinements, plan, order, Warnings(plan, issues, refinements)), sprint.Name);
    }

    public async Task<VersionResult<IReadOnlyList<RefinementRecord>>> RequestRefinementsAsync(RequestRefinementCommand command, CancellationToken cancellationToken)
    {
        var keys = (command.IssueKeys ?? []).Select(key => key.Trim()).Where(key => key.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (keys.Count == 0 || keys.Count > MaxTicketsPerRequest)
        {
            return VersionResult.Fail<IReadOnlyList<RefinementRecord>>(ControlErrorKind.Invalid, $"Choose between 1 and {MaxTicketsPerRequest} tickets.");
        }

        return await Receipts.OnceAsync(database, clock, command.RequestId, RefineCommand, command with { RequestId = string.Empty }, async session =>
        {
            var analyst = (await agents.CurrentAsync(session)).FindByRole(RoleKeys.Analyst);
            if (analyst is null)
            {
                return VersionResult.Fail<IReadOnlyList<RefinementRecord>>(ControlErrorKind.Unavailable, "The team has no Analyst to refine tickets.");
            }

            var model = string.IsNullOrWhiteSpace(command.Model) ? analyst.Model : command.Model.Trim();
            var effort = string.IsNullOrWhiteSpace(command.Effort) ? analyst.Effort : command.Effort.Trim();
            if ((await pool.CurrentAsync(session)).Catalog.Check(analyst.Provider, model, effort) is { } notAllowed)
            {
                return VersionResult.Fail<IReadOnlyList<RefinementRecord>>(ControlErrorKind.Invalid, notAllowed);
            }

            var created = new List<RefinementRecord>();
            foreach (var key in keys)
            {
                var record = new RefinementRecord(Ids.New("ref"), command.Source, key, model, effort, RefinementState.Queued, null, null, null, null, null, clock.GetUtcNow());
                await session.ExecuteAsync(
                    $"INSERT INTO refinement_runs ({RefinementColumns}) VALUES (@Id, @Source, @IssueKey, @Model, @Effort, @State, NULL, NULL, NULL, NULL, NULL, @CreatedAt)",
                    new { record.Id, record.Source, record.IssueKey, record.Model, record.Effort, State = record.State.ToString(), record.CreatedAt });
                await jobs.EnqueueAsync(session, JobScope, JobKind, record.Id);
                created.Add(record);
            }

            return VersionResult.Ok<IReadOnlyList<RefinementRecord>>(created, $"{created.Count} refinement(s) queued with {model} ({effort}).");
        }, cancellationToken);
    }

    public Task<IReadOnlyList<RefinementRecord>> RefinementsAsync(DbSession session, string issueKey) =>
        session.QueryAsync($"SELECT {RefinementColumns} FROM refinement_runs WHERE issue_key = @IssueKey ORDER BY created_at DESC, id DESC LIMIT 20", Map, new { IssueKey = issueKey });

    public async Task<VersionResult<DropPlan>> SaveDropPlanAsync(string sprintKey, SaveDropPlanCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadSprintAsync(sprintKey, cancellationToken);
        if (loaded.Error is { } error)
        {
            return VersionResult.Fail<DropPlan>(ToControl(error.Kind), error.Message);
        }

        var (sprint, issues) = loaded.Value!.Value;
        return await Receipts.OnceAsync(database, clock, command.RequestId, SaveCommand, new { sprintKey, command = command with { RequestId = string.Empty } }, async session =>
        {
            var current = await PlanAsync(session, sprintKey);
            if (current.Revision != command.ExpectedRevision)
            {
                return VersionResult.Fail<DropPlan>(ControlErrorKind.Conflict, $"The Drop Plan changed since you loaded it (now revision {current.Revision}). Reload to see the other changes.");
            }

            var entries = DropPlanValidator.Normalize(command.Entries);
            var problems = DropPlanValidator.Validate(entries, sprint, issues.Select(issue => issue.Reference.Key).ToList());
            if (problems.Count > 0)
            {
                return VersionResult.Fail<DropPlan>(ControlErrorKind.Invalid, "The Drop Plan has problems.", problems);
            }

            var saved = new DropPlan(sprintKey, current.Revision + 1, clock.GetUtcNow(), options.OperatorLabel, entries);
            await session.ExecuteAsync(
                """
                INSERT INTO drop_plans (sprint_id, revision, updated_at, actor, entries_json) VALUES (@SprintKey, @Revision, @UpdatedAt, @Actor, @Entries)
                ON CONFLICT (sprint_id) DO UPDATE SET revision = excluded.revision, updated_at = excluded.updated_at, actor = excluded.actor, entries_json = excluded.entries_json
                """,
                new { saved.SprintKey, saved.Revision, saved.UpdatedAt, saved.Actor, Entries = EngineJson.Serialize(saved.Entries) });
            return VersionResult.Ok<DropPlan>(saved, $"Drop Plan revision {saved.Revision} saved.");
        }, cancellationToken);
    }

    internal static Task<RefinementRecord?> GetAsync(DbSession session, string id) =>
        session.SingleAsync($"SELECT {RefinementColumns} FROM refinement_runs WHERE id = @Id", Map, new { Id = id });

    internal static Task FinishAsync(DbSession session, string id, RefinementReply? reply, ResearchNote? research, string? error, long durationMs) =>
        session.ExecuteAsync(
            """
            UPDATE refinement_runs SET state = @State, verdict = @Verdict, report_json = @Report, research_json = @Research, error = @Error, usage_json = @Usage, duration_ms = @Duration, model = COALESCE(@Model, model), effort = COALESCE(@Effort, effort)
            WHERE id = @Id
            """,
            new
            {
                Id = id,
                State = (reply?.Report is null ? RefinementState.Failed : RefinementState.Completed).ToString(),
                Verdict = reply?.Report?.Verdict,
                Report = reply?.Report is null ? null : EngineJson.Serialize(reply.Report),
                Research = research is null ? null : EngineJson.Serialize(research),
                Error = reply?.Report is null ? error ?? reply?.Error ?? "The refinement failed." : null,
                Usage = reply is null ? null : EngineJson.Serialize(reply.Usage),
                Duration = durationMs,
                Model = reply is null || reply.Model.Length == 0 ? null : reply.Model,
                Effort = reply is null || reply.Effort.Length == 0 ? null : reply.Effort,
            });

    private static async Task<DropPlan> PlanAsync(DbSession session, string sprintKey) =>
        await session.SingleAsync(
            "SELECT sprint_id, revision, updated_at, actor, entries_json FROM drop_plans WHERE sprint_id = @SprintKey",
            reader => new DropPlan(reader.Required("sprint_id"), reader.Number("revision"), reader.Time("updated_at"), reader.Required("actor"), EngineJson.Deserialize<List<DropPlanEntry>>(reader.Required("entries_json")) ?? []),
            new { SprintKey = sprintKey })
        ?? new DropPlan(sprintKey, 0, null, null, []);

    private async Task<ConnectorResult<(Sprint Sprint, IReadOnlyList<SprintIssue> Issues)?>> LoadSprintAsync(string sprintKey, CancellationToken cancellationToken)
    {
        var split = sprintKey.IndexOf(':', StringComparison.Ordinal);
        var source = split > 0 ? sprintSources.FirstOrDefault(candidate => candidate.Source == sprintKey[..split]) : null;
        if (source is null)
        {
            return ConnectorResult.Fail<(Sprint, IReadOnlyList<SprintIssue>)?>("work", ConnectorErrorKind.NotFound, $"'{sprintKey}' is not a known sprint. Use source:id, for example local:local.");
        }

        var id = sprintKey[(split + 1)..];
        var sprints = await source.SprintsAsync(cancellationToken);
        if (!sprints.IsSuccess)
        {
            return ConnectorResult.Fail<(Sprint, IReadOnlyList<SprintIssue>)?>(sprints.Error!);
        }

        var sprint = sprints.Value!.FirstOrDefault(candidate => candidate.Id == id);
        if (sprint is null)
        {
            return ConnectorResult.Fail<(Sprint, IReadOnlyList<SprintIssue>)?>(source.Source, ConnectorErrorKind.NotFound, $"Sprint '{id}' is not active or upcoming in {source.Source}.");
        }

        var issues = await source.IssuesAsync(id, cancellationToken);
        return issues.IsSuccess
            ? ConnectorResult.Ok<(Sprint, IReadOnlyList<SprintIssue>)?>((sprint, issues.Value!))
            : ConnectorResult.Fail<(Sprint, IReadOnlyList<SprintIssue>)?>(issues.Error!);
    }

    private List<PlanWarning> Warnings(DropPlan plan, IReadOnlyList<SprintIssue> issues, IReadOnlyList<RefinementRecord> refinements)
    {
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var inSprint = issues.Select(issue => issue.Reference.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var ready = refinements.Where(record => record.Verdict == RefinementVerdicts.Ready).Select(record => record.IssueKey).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var warnings = new List<PlanWarning>();
        foreach (var entry in plan.Entries)
        {
            if (!inSprint.Contains(entry.IssueKey))
            {
                warnings.Add(new PlanWarning(entry.IssueKey, "stale", $"{entry.IssueKey} has left the sprint. Remove it from the plan."));
            }

            var waiting = entry.DependsOn.Where(dependency => !ready.Contains(dependency)).ToList();
            if (waiting.Count > 0)
            {
                warnings.Add(new PlanWarning(entry.IssueKey, "blocked", $"{entry.IssueKey} waits for {string.Join(", ", waiting)}, not yet refined as ready."));
            }

            if (entry.End is { } end && end < today && !ready.Contains(entry.IssueKey))
            {
                warnings.Add(new PlanWarning(entry.IssueKey, "overdue", $"{entry.IssueKey} was planned to finish {end:yyyy-MM-dd} and is not ready yet."));
            }
        }

        foreach (var issue in issues)
        {
            var entry = plan.Entries.FirstOrDefault(candidate => string.Equals(candidate.IssueKey, issue.Reference.Key, StringComparison.OrdinalIgnoreCase));
            var unplanned = issue.BlockedBy.Where(blocker => entry is null || !entry.DependsOn.Contains(blocker, StringComparer.OrdinalIgnoreCase)).ToList();
            if (entry is not null && unplanned.Count > 0)
            {
                warnings.Add(new PlanWarning(issue.Reference.Key, "blocked", $"The ticket says it is blocked by {string.Join(", ", unplanned)}; add the dependency to the plan."));
            }
        }

        return warnings;
    }

    private static ControlErrorKind ToControl(ConnectorErrorKind kind) => kind switch
    {
        ConnectorErrorKind.NotFound => ControlErrorKind.NotFound,
        ConnectorErrorKind.Invalid => ControlErrorKind.Invalid,
        _ => ControlErrorKind.Unavailable,
    };

    private static RefinementRecord Map(SqliteDataReader reader) => new(
        reader.Required("id"),
        reader.Required("source"),
        reader.Required("issue_key"),
        reader.Required("model"),
        reader.Required("effort"),
        reader.Enum<RefinementState>("state"),
        reader.Text("verdict"),
        EngineJson.Deserialize<RefinementReport>(reader.Text("report_json")),
        EngineJson.Deserialize<ResearchNote>(reader.Text("research_json")),
        reader.Text("error"),
        reader.IsDBNull(reader.GetOrdinal("duration_ms")) ? null : reader.Number("duration_ms"),
        reader.Time("created_at"));
}

internal sealed class RefinementJobHandler(
    IEnumerable<IWorkItemSource> sources,
    IKnowledge knowledge,
    IConnections connections,
    IImpactRouter router,
    IAgents agents,
    ISkills skills,
    IRefinementAnalyst analyst,
    EngineOptions options) : JobHandler<RefinementJobHandler.Input, RefinementJobHandler.Output>
{
    private const int KnowledgeHits = 3;

    public override string Kind => Work.JobKind;

    protected override async Task<Input?> PrepareAsync(DbSession session, Job job)
    {
        var record = await Work.GetAsync(session, job.RefId);
        if (record is null || record.State != RefinementState.Queued)
        {
            return null;
        }

        var analystProfile = (await agents.CurrentAsync(session)).FindByRole(RoleKeys.Analyst);
        var current = (await skills.CurrentAsync(session)).ToDictionary(skill => skill.SkillId, StringComparer.Ordinal);
        IReadOnlyList<SkillSnapshot> snapshots = analystProfile is null
            ? []
            : analystProfile.Skills.Where(current.ContainsKey).Select(id => new SkillSnapshot(id, current[id].Version.ToString(System.Globalization.CultureInfo.InvariantCulture), current[id].Instructions)).ToList();
        var rules = await connections.CurrentAsync(session);
        return new Input(record, analystProfile, snapshots, rules.Domains, options.RepositoryFor(record.Source, record.IssueKey));
    }

    protected override async Task<Output> ExecuteAsync(Input input, CancellationToken cancellationToken)
    {
        var timer = Stopwatch.StartNew();
        var record = input.Record;
        var source = sources.FirstOrDefault(candidate => candidate.Source == record.Source);
        if (source is null)
        {
            return new Output(null, null, $"Work item source '{record.Source}' is not configured.", timer.ElapsedMilliseconds);
        }

        var item = await source.GetAsync(record.IssueKey, cancellationToken);
        if (!item.IsSuccess)
        {
            return new Output(null, null, $"Could not read {record.IssueKey}: {item.Error!.Message}", timer.ElapsedMilliseconds);
        }

        var workItem = item.Value!;
        var ticket = Ticket(workItem);
        var context = new List<ContextSection>();

        var search = await knowledge.SearchAsync(workItem.Title, KnowledgeHits, cancellationToken);
        var hits = search.Hits.Where(hit => !hit.Title.StartsWith(record.IssueKey + ":", StringComparison.OrdinalIgnoreCase)).Take(KnowledgeHits * 2).ToList();
        ResearchNote research;
        if (hits.Count > 0)
        {
            context.Add(new ContextSection("Related knowledge", string.Join("\n\n", hits.Select(hit => $"{hit.Title} ({hit.Source}{(hit.Url is null ? string.Empty : $", {hit.Url}")})\n{hit.Excerpt}"))));
            research = new ResearchNote(ResearchNote.Searched, hits.Select(hit => $"{hit.Source}: {hit.Title}").ToList(), search.Failures.Count == 0 ? null : string.Join("; ", search.Failures.Select(failure => $"{failure.Source}: {failure.Message}")));
        }
        else
        {
            var reason = search.Failures.Count > 0
                ? string.Join("; ", search.Failures.Select(failure => $"{failure.Source}: {failure.Message}"))
                : "No connected source had related knowledge.";
            research = new ResearchNote(ResearchNote.Unavailable, [], reason);
            context.Add(new ContextSection("Related knowledge", $"None available ({reason}). Judge the ticket on its own text and say what you could not check."));
        }

        if (input.RepositoryKey is not null && input.Domains.Count > 0)
        {
            var route = router.Route(input.Domains, input.RepositoryKey, router.Citations(ticket));
            if (route.Domains.Count > 0)
            {
                context.Add(new ContextSection(
                    "Domain rules this ticket touches",
                    string.Join("\n", route.Domains.Select(domain => $"- {domain.Name} ({domain.Reason}): {string.Join("; ", domain.Checklist)}"))));
            }
        }

        var reply = await analyst.RefineAsync(new RefinementRequest(record.Id, record.IssueKey, ticket, context, input.Analyst, input.Skills, record.Model, record.Effort), cancellationToken);
        return new Output(reply, research, reply.Error, timer.ElapsedMilliseconds);
    }

    protected override Task CompleteAsync(DbSession session, Job job, Input input, Output output) =>
        Work.FinishAsync(session, job.RefId, output.Reply, output.Research, output.Error, output.DurationMs);

    public override Task AbandonAsync(DbSession session, Job job, string reason) =>
        Work.FinishAsync(session, job.RefId, null, null, reason, 0);

    private static string Ticket(WorkItem item)
    {
        var text = new StringBuilder();
        text.Append(item.Reference.Key).Append(": ").AppendLine(item.Title);
        text.AppendLine().AppendLine(item.Description);
        foreach (var (name, value) in item.Fields)
        {
            text.Append("- ").Append(name).Append(": ").AppendLine(value);
        }

        foreach (var comment in item.Comments.TakeLast(10))
        {
            text.Append("Comment by ").Append(comment.Author).Append(": ").AppendLine(comment.Body);
        }

        return text.ToString().Trim();
    }

    internal sealed record Input(RefinementRecord Record, AgentProfileSnapshot? Analyst, IReadOnlyList<SkillSnapshot> Skills, IReadOnlyList<DomainRule> Domains, string? RepositoryKey);

    internal sealed record Output(RefinementReply? Reply, ResearchNote? Research, string? Error, long DurationMs);
}
