using System.Text.Json;
using TokyoWS.Engine.Infra;

namespace TokyoWS.Api.Projects;

internal sealed record ProjectInfo(string Key, string Name, string Root);

internal sealed record ProjectRepository(string Key, string Path, string? DefaultBranch, bool Direct);

internal sealed record ProjectIntegration(string Name, bool Enabled, JsonElement Settings);

internal sealed record TeamLeadDocument(string Name, string Content, DateTimeOffset UpdatedAt);

internal sealed record WorkItemSettings(string Provider, string Directory, string? Repository)
{
    public const string Files = "local";
    public const string Jira = "jira";
    public const string GitHub = "github";

    public static readonly IReadOnlyList<string> Providers = [Files, Jira, GitHub];

    public string Mode => Provider == Files ? "offline" : "online";
}

internal sealed record ProjectSnapshot(
    ProjectInfo Project,
    IReadOnlyList<ProjectRepository> Repositories,
    WorkItemSettings WorkItems,
    IReadOnlyDictionary<string, ProjectIntegration> Integrations,
    IReadOnlyDictionary<string, string> Settings,
    IReadOnlyList<TeamLeadDocument> TeamLead)
{
    public ProjectLayout Layout => ProjectLayout.For(Project.Root);

    public string? Setting(string name) => Settings.GetValueOrDefault(name);
}

internal static class ProjectSettingNames
{
    public const string WorkItemsProvider = "work-items.provider";
    public const string WorkItemsDirectory = "work-items.directory";
    public const string WorkItemsRepository = "work-items.repository";
}

internal static class ProjectStore
{
    public static async Task<ProjectSnapshot> CreateAsync(ProjectLayout layout, string key, string name, IReadOnlyDictionary<string, string> teamLead, DateTimeOffset now, CancellationToken cancellationToken)
    {
        layout.Create();
        using var database = new Database(layout.Database);
        await database.MigrateAsync([new ProjectSchema()], cancellationToken);
        await using (var session = await database.BeginAsync(cancellationToken))
        {
            var existing = await session.ScalarAsync<string>("SELECT key FROM project WHERE id = 1");
            if (existing is not null && !string.Equals(existing, key, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"The folder already holds project {existing}.");
            }

            await session.ExecuteAsync(
                "INSERT INTO project (id, key, name, created_at) VALUES (1, @key, @name, @now) ON CONFLICT (id) DO UPDATE SET name = excluded.name",
                new { key, name, now });
            if (await session.ScalarAsync<long>("SELECT COUNT(*) FROM team_lead_documents") == 0)
            {
                foreach (var (document, content) in teamLead)
                {
                    await session.ExecuteAsync("INSERT INTO team_lead_documents (name, content, updated_at) VALUES (@document, @content, @now)", new { document, content, now });
                }
            }

            await session.CommitAsync();
        }

        return await LoadAsync(layout, cancellationToken);
    }

    public static async Task<ProjectSnapshot> LoadAsync(ProjectLayout layout, CancellationToken cancellationToken)
    {
        using var database = new Database(layout.Database);
        await database.MigrateAsync([new ProjectSchema()], cancellationToken);
        await using var session = await database.ReadAsync(cancellationToken);
        return await ReadAsync(session, layout) ?? throw new InvalidOperationException($"{layout.Database} is not a TokyoWS project.");
    }

    public static async Task<ProjectSnapshot?> ReadAsync(DbSession session, ProjectLayout layout)
    {
        var project = await session.SingleAsync("SELECT key, name FROM project WHERE id = 1", reader => new ProjectInfo(reader.Required("key"), reader.Required("name"), layout.Root));
        if (project is null)
        {
            return null;
        }

        var repositories = await session.QueryAsync(
            "SELECT key, path, default_branch, direct FROM project_repositories ORDER BY key",
            reader => new ProjectRepository(reader.Required("key"), reader.Required("path"), reader.Text("default_branch"), reader.Bool("direct")));
        var settings = (await session.QueryAsync("SELECT name, value FROM project_settings", reader => (Name: reader.Required("name"), Value: reader.Required("value"))))
            .ToDictionary(row => row.Name, row => row.Value, StringComparer.Ordinal);
        var integrations = (await session.QueryAsync(
            "SELECT name, enabled, settings FROM project_integrations",
            reader => new ProjectIntegration(reader.Required("name"), reader.Bool("enabled"), JsonDocument.Parse(reader.Required("settings")).RootElement.Clone())))
            .ToDictionary(integration => integration.Name, StringComparer.OrdinalIgnoreCase);
        var teamLead = await session.QueryAsync(
            "SELECT name, content, updated_at FROM team_lead_documents ORDER BY name",
            reader => new TeamLeadDocument(reader.Required("name"), reader.Required("content"), reader.Time("updated_at")));
        var provider = settings.GetValueOrDefault(ProjectSettingNames.WorkItemsProvider) ?? WorkItemSettings.Files;
        var workItems = new WorkItemSettings(
            WorkItemSettings.Providers.Contains(provider) ? provider : WorkItemSettings.Files,
            settings.GetValueOrDefault(ProjectSettingNames.WorkItemsDirectory) ?? layout.WorkItems,
            settings.GetValueOrDefault(ProjectSettingNames.WorkItemsRepository));
        return new ProjectSnapshot(project, repositories, workItems, integrations, settings, teamLead);
    }

    public static Task SaveSettingAsync(DbSession session, string name, string? value, DateTimeOffset now) =>
        string.IsNullOrWhiteSpace(value)
            ? session.ExecuteAsync("DELETE FROM project_settings WHERE name = @name", new { name })
            : session.ExecuteAsync(
                "INSERT INTO project_settings (name, value, updated_at) VALUES (@name, @value, @now) ON CONFLICT (name) DO UPDATE SET value = excluded.value, updated_at = excluded.updated_at",
                new { name, value = value.Trim(), now });

    public static Task SaveRepositoryAsync(DbSession session, ProjectRepository repository, DateTimeOffset now) =>
        session.ExecuteAsync(
            """
            INSERT INTO project_repositories (key, path, default_branch, direct, created_at) VALUES (@Key, @Path, @DefaultBranch, @Direct, @now)
            ON CONFLICT (key) DO UPDATE SET path = excluded.path, default_branch = excluded.default_branch, direct = excluded.direct
            """,
            new { repository.Key, repository.Path, repository.DefaultBranch, repository.Direct, now });

    public static Task<int> DeleteRepositoryAsync(DbSession session, string key) =>
        session.ExecuteAsync("DELETE FROM project_repositories WHERE key = @key", new { key });

    public static Task SaveIntegrationAsync(DbSession session, string name, bool enabled, JsonElement settings, DateTimeOffset now) =>
        session.ExecuteAsync(
            """
            INSERT INTO project_integrations (name, enabled, settings, updated_at) VALUES (@name, @enabled, @settings, @now)
            ON CONFLICT (name) DO UPDATE SET enabled = excluded.enabled, settings = excluded.settings, updated_at = excluded.updated_at
            """,
            new { name, enabled, settings = settings.GetRawText(), now });

    public static Task SaveTeamLeadAsync(DbSession session, string name, string content, DateTimeOffset now) =>
        session.ExecuteAsync(
            "INSERT INTO team_lead_documents (name, content, updated_at) VALUES (@name, @content, @now) ON CONFLICT (name) DO UPDATE SET content = excluded.content, updated_at = excluded.updated_at",
            new { name, content, now });
}
