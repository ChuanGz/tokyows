using System.Text.Json;
using System.Text.RegularExpressions;
using TokyoWS.Api.Engine;
using TokyoWS.Connectors.Contract;
using TokyoWS.Connectors.Host;
using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Modules.Repositories.Contract;

namespace TokyoWS.Api.Projects;

internal sealed record CreateProjectRequest(string? Key, string? Name, string? Root);

internal sealed record OpenProjectRequest(string? Key, string? Root);

internal sealed record RepositoryRequest(string? Key, string? Path, string? Url, string? DefaultBranch);

internal sealed record WorkItemsRequest(string? Provider, string? Directory, string? Repository);

internal sealed record IntegrationRequest(bool Enabled, JsonElement Settings);

internal sealed record TeamLeadRequest(string? Content);

internal sealed record DetectRequest(string? Source, string? Key, string? RepositoryKey);

internal static partial class ProjectEndpoints
{
    private static readonly string[] Integrations = [WorkItemSettings.Jira, WorkItemSettings.GitHub, "confluence", "bitbucket", "webex"];

    [GeneratedRegex("^[a-z0-9][a-z0-9._-]{0,63}$")]
    private static partial Regex RepositoryKey();

    [GeneratedRegex("^[a-z0-9][a-z0-9._-]{0,63}\\.md$")]
    private static partial Regex DocumentName();

    public static void MapProjectEndpoints(this WebApplication app)
    {
        app.MapGet("/api/features", (ProjectSession session, IConfiguration configuration) =>
        {
            var open = session.Project is not null;
            var flags = WorkspaceSettings.EngineFeatures.ToDictionary(
                feature => char.ToLowerInvariant(feature[0]) + feature[1..],
                feature => (object?)WorkbenchFeatures.Enabled(configuration, feature, open));
            flags["project"] = session.Project is { } project ? Describe(project, session) : null;
            return Results.Ok(flags);
        });

        var projects = app.MapGroup("/api/projects");
        projects.MapGet("", (ProjectSession session) => Results.Ok(new
        {
            Current = session.Project is { } project ? Describe(project, session) : null,
            session.Boot.Registry.Read().Projects,
            DefaultParent = session.Boot.ProjectsParent,
            session.ChangesPending,
        }));
        projects.MapPost("", CreateAsync);
        projects.MapPost("/open", OpenAsync);
        projects.MapPost("/reload", ReloadAsync);
        projects.MapDelete("/{key}", (string key, ProjectSession session) =>
        {
            session.Boot.Registry.Forget(key);
            if (string.Equals(session.Project?.Project.Key, key, StringComparison.Ordinal))
            {
                session.RequestReload();
            }

            return Results.NoContent();
        });

        var project = app.Feature("/api/project", "Settings");
        project.MapGet("", async (ProjectSession session, Database database, CancellationToken cancellationToken) =>
            await ReadAsync(session, database, cancellationToken) is { } snapshot ? Results.Ok(View(snapshot, session)) : NoProject());
        project.MapGet("/repositories/{key}/status", async (string key, ProjectSession session, Database database, CancellationToken cancellationToken) =>
        {
            var snapshot = await ReadAsync(session, database, cancellationToken);
            var repository = snapshot?.Repositories.FirstOrDefault(item => string.Equals(item.Key, key, StringComparison.OrdinalIgnoreCase));
            return repository is null ? Results.NotFound() : Results.Ok(await GitRepositories.InspectAsync(repository.Path, cancellationToken));
        });
        project.MapPost("/repositories", AddRepositoryAsync);
        project.MapPut("/repositories/{key}", UpdateRepositoryAsync);
        project.MapDelete("/repositories/{key}", async (string key, ProjectSession session, Database database, CancellationToken cancellationToken) =>
        {
            await using var db = await database.BeginAsync(cancellationToken);
            var removed = await ProjectStore.DeleteRepositoryAsync(db, key);
            await db.ExecuteAsync("DELETE FROM work_item_repositories WHERE repository_key = @key COLLATE NOCASE", new { key });
            await db.CommitAsync();
            session.MarkChanged();
            return removed == 0 ? Results.NotFound() : Results.NoContent();
        });
        project.MapGet("/assignments", async (Database database, IRepositoryResolver resolver, CancellationToken cancellationToken) =>
        {
            await using var db = await database.ReadAsync(cancellationToken);
            return Results.Ok(await resolver.ListAsync(db));
        });
        project.MapPost("/assignments/detect", DetectAsync);
        project.MapDelete("/assignments/{source}/{key}", async (string source, string key, Database database, IRepositoryResolver resolver, CancellationToken cancellationToken) =>
        {
            await using var db = await database.BeginAsync(cancellationToken);
            var removed = await resolver.ForgetAsync(db, source, key);
            await db.CommitAsync();
            return removed ? Results.NoContent() : Results.NotFound();
        });
        project.MapPut("/work-items", SaveWorkItemsAsync);
        project.MapPut("/integrations/{name}", SaveIntegrationAsync);
        project.MapPut("/team-lead/{name}", SaveTeamLeadAsync);
        project.MapPost("/github/check", async (ProjectSession session, Database database, IGitHubIssueSync github, CancellationToken cancellationToken) =>
            await ReadAsync(session, database, cancellationToken) is { } snapshot
                ? Results.Ok(await github.CheckAsync(OfflineItems(snapshot).Length, cancellationToken))
                : NoProject());
        project.MapPost("/github/sync", async (ProjectSession session, Database database, IGitHubIssueSync github, CancellationToken cancellationToken) =>
        {
            if (await ReadAsync(session, database, cancellationToken) is not { } snapshot)
            {
                return NoProject();
            }

            var directory = OfflineDirectory(snapshot);
            return Directory.Exists(directory)
                ? Results.Ok(await github.SyncFromDirectoryAsync(directory, cancellationToken))
                : Invalid($"The offline work item folder {directory} does not exist.");
        });
    }

    private static async Task<IResult> DetectAsync(DetectRequest request, IEnumerable<IWorkItemSource> sources, IRepositoryResolver resolver, CancellationToken cancellationToken)
    {
        var source = sources.FirstOrDefault(candidate => string.Equals(candidate.Source, request.Source, StringComparison.OrdinalIgnoreCase));
        if (source is null || string.IsNullOrWhiteSpace(request.Key))
        {
            return Invalid("Give a known work item source and key.");
        }

        var item = await source.GetAsync(request.Key.Trim(), cancellationToken);
        return item.IsSuccess
            ? Results.Ok(await resolver.ResolveAsync(item.Value!, request.RepositoryKey, cancellationToken))
            : Results.NotFound(new { Message = item.Error!.ToString() });
    }

    private static async Task<IResult> CreateAsync(CreateProjectRequest request, ProjectSession session, TimeProvider clock, CancellationToken cancellationToken)
    {
        var key = request.Key?.Trim().ToUpperInvariant();
        if (!ProjectRegistry.IsValidKey(key))
        {
            return Invalid("The project key needs 2 to 10 letters or digits and must start with a letter, for example ECOM.");
        }

        if (string.IsNullOrWhiteSpace(request.Name))
        {
            return Invalid("The project name is required.");
        }

        if (session.Boot.Registry.Find(key!) is not null)
        {
            return Results.Conflict(new { Message = $"Project {key} is already registered. Open it instead." });
        }

        var layout = ProjectLayout.For(string.IsNullOrWhiteSpace(request.Root) ? Path.Combine(session.Boot.ProjectsParent, key!) : request.Root.Trim());
        if (ProjectLayout.Exists(layout.Root))
        {
            return Results.Conflict(new { Message = $"{layout.Root} already holds a project. Open it instead." });
        }

        var created = await ProjectBoot.CreateAsync(layout, key!, request.Name.Trim(), clock, cancellationToken);
        session.Boot.Registry.Open(new RegisteredProject(created.Project.Key, created.Project.Name, created.Project.Root, null), clock.GetUtcNow());
        session.RequestReload();
        return Results.Ok(new { created.Project, Reloading = true });
    }

    private static async Task<IResult> OpenAsync(OpenProjectRequest request, ProjectSession session, TimeProvider clock, CancellationToken cancellationToken)
    {
        var root = request.Root?.Trim() ?? (request.Key is null ? null : session.Boot.Registry.Find(request.Key.Trim().ToUpperInvariant())?.Root);
        if (root is null || !ProjectLayout.Exists(root))
        {
            return Results.NotFound(new { Message = root is null ? "That project is not registered." : $"{root} does not hold a {ProjectLayout.DatabaseFile}." });
        }

        var snapshot = await ProjectStore.LoadAsync(ProjectLayout.For(root), cancellationToken);
        var other = session.Boot.Registry.Find(snapshot.Project.Key);
        if (other is not null && !string.Equals(ProjectLayout.For(other.Root).Root, snapshot.Project.Root, StringComparison.OrdinalIgnoreCase))
        {
            return Results.Conflict(new { Message = $"Another folder is registered as project {snapshot.Project.Key}: {other.Root}." });
        }

        session.Boot.Registry.Open(new RegisteredProject(snapshot.Project.Key, snapshot.Project.Name, snapshot.Project.Root, null), clock.GetUtcNow());
        session.RequestReload();
        return Results.Ok(new { snapshot.Project, Reloading = true });
    }

    private static async Task<IResult> ReloadAsync(bool? force, ProjectSession session, Database database, WorkspaceSettings settings, CancellationToken cancellationToken)
    {
        if (settings.EngineEnabled && force != true)
        {
            await using var db = await database.ReadAsync(cancellationToken);
            var running = await db.ScalarAsync<long>("SELECT COUNT(*) FROM jobs WHERE status = 'running'");
            if (running > 0)
            {
                return Results.Conflict(new { Message = $"{running} job(s) are running. Reloading stops them; wait or reload with force." });
            }
        }

        session.RequestReload();
        return Results.Accepted(value: new { Reloading = true });
    }

    private static async Task<IResult> AddRepositoryAsync(RepositoryRequest request, ProjectSession session, Database database, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (await ReadAsync(session, database, cancellationToken) is not { } snapshot)
        {
            return NoProject();
        }

        var key = request.Key?.Trim().ToLowerInvariant();
        if (key is null || !RepositoryKey().IsMatch(key))
        {
            return Invalid("The repository key needs lower-case letters, digits, '.', '_' or '-', for example commerce-system.");
        }

        if (snapshot.Repositories.Any(item => string.Equals(item.Key, key, StringComparison.OrdinalIgnoreCase)))
        {
            return Results.Conflict(new { Message = $"Repository {key} is already configured." });
        }

        var path = request.Path?.Trim();
        if (!string.IsNullOrWhiteSpace(request.Url))
        {
            path = Path.Combine(snapshot.Layout.Repositories, key);
            if (Directory.Exists(path) && Directory.EnumerateFileSystemEntries(path).Any())
            {
                return Results.Conflict(new { Message = $"{path} already exists. Link it instead of cloning." });
            }

            var clone = await GitRepositories.CloneAsync(request.Url.Trim(), path, cancellationToken);
            if (!clone.Succeeded)
            {
                return Invalid($"git clone failed: {clone.Error.Trim()}");
            }
        }

        if (string.IsNullOrWhiteSpace(path))
        {
            return Invalid("Give the path of a cloned repository or a URL to clone.");
        }

        var status = await GitRepositories.InspectAsync(path, cancellationToken);
        if (!status.IsGitRoot)
        {
            return Invalid(status.Problem ?? "The folder is not a Git repository.");
        }

        var repository = new ProjectRepository(key, status.Path, Blank(request.DefaultBranch) ?? status.DefaultBranch, Direct: true);
        await using var db = await database.BeginAsync(cancellationToken);
        await ProjectStore.SaveRepositoryAsync(db, repository, clock.GetUtcNow());
        await db.CommitAsync();
        session.MarkChanged();
        return Results.Ok(new { Repository = repository, Status = status });
    }

    private static async Task<IResult> UpdateRepositoryAsync(string key, RepositoryRequest request, ProjectSession session, Database database, TimeProvider clock, CancellationToken cancellationToken)
    {
        var snapshot = await ReadAsync(session, database, cancellationToken);
        var existing = snapshot?.Repositories.FirstOrDefault(item => string.Equals(item.Key, key, StringComparison.OrdinalIgnoreCase));
        if (existing is null)
        {
            return Results.NotFound();
        }

        var path = Blank(request.Path) ?? existing.Path;
        var status = await GitRepositories.InspectAsync(path, cancellationToken);
        if (!status.IsGitRoot)
        {
            return Invalid(status.Problem ?? "The folder is not a Git repository.");
        }

        var repository = existing with { Path = status.Path, DefaultBranch = Blank(request.DefaultBranch) ?? existing.DefaultBranch ?? status.DefaultBranch };
        await using var db = await database.BeginAsync(cancellationToken);
        await ProjectStore.SaveRepositoryAsync(db, repository, clock.GetUtcNow());
        await db.CommitAsync();
        session.MarkChanged();
        return Results.Ok(new { Repository = repository, Status = status });
    }

    private static async Task<IResult> SaveWorkItemsAsync(WorkItemsRequest request, ProjectSession session, Database database, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (await ReadAsync(session, database, cancellationToken) is not { } snapshot)
        {
            return NoProject();
        }

        var provider = request.Provider?.Trim().ToLowerInvariant();
        if (provider is null || !WorkItemSettings.Providers.Contains(provider))
        {
            return Invalid($"The work item source must be one of {string.Join(", ", WorkItemSettings.Providers)}.");
        }

        var repository = Blank(request.Repository);
        if (repository is not null && !snapshot.Repositories.Any(item => string.Equals(item.Key, repository, StringComparison.OrdinalIgnoreCase)))
        {
            return Invalid($"Repository {repository} is not configured.");
        }

        var directory = Blank(request.Directory);
        var now = clock.GetUtcNow();
        await using var db = await database.BeginAsync(cancellationToken);
        await ProjectStore.SaveSettingAsync(db, ProjectSettingNames.WorkItemsProvider, provider, now);
        await ProjectStore.SaveSettingAsync(db, ProjectSettingNames.WorkItemsDirectory, directory is null ? null : Path.GetFullPath(directory, snapshot.Project.Root), now);
        await ProjectStore.SaveSettingAsync(db, ProjectSettingNames.WorkItemsRepository, repository, now);
        await db.CommitAsync();
        session.MarkChanged();
        return Results.NoContent();
    }

    private static async Task<IResult> SaveIntegrationAsync(string name, IntegrationRequest request, ProjectSession session, Database database, TimeProvider clock, CancellationToken cancellationToken)
    {
        var integration = name.Trim().ToLowerInvariant();
        if (!Integrations.Contains(integration))
        {
            return Results.NotFound();
        }

        if (request.Settings.ValueKind != JsonValueKind.Object)
        {
            return Invalid("Settings must be a JSON object.");
        }

        if (request.Settings.EnumerateObject().Any(property => property.Name.Contains("token", StringComparison.OrdinalIgnoreCase) && !string.Equals(property.Name, "tokenEnv", StringComparison.Ordinal)))
        {
            return Invalid("Store the name of the environment variable that holds the token (tokenEnv), never the token itself.");
        }

        if (await ReadAsync(session, database, cancellationToken) is null)
        {
            return NoProject();
        }

        await using var db = await database.BeginAsync(cancellationToken);
        await ProjectStore.SaveIntegrationAsync(db, integration, request.Enabled, request.Settings, clock.GetUtcNow());
        await db.CommitAsync();
        session.MarkChanged();
        return Results.NoContent();
    }

    private static async Task<IResult> SaveTeamLeadAsync(string name, TeamLeadRequest request, ProjectSession session, Database database, WorkspaceSettings settings, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (!DocumentName().IsMatch(name))
        {
            return Invalid("A Team Lead document name is lower-case and ends with .md, for example knowledge.md.");
        }

        if (string.IsNullOrWhiteSpace(request.Content))
        {
            return Invalid("The document needs content.");
        }

        if (await ReadAsync(session, database, cancellationToken) is null)
        {
            return NoProject();
        }

        await using var db = await database.BeginAsync(cancellationToken);
        await ProjectStore.SaveTeamLeadAsync(db, name, request.Content, clock.GetUtcNow());
        await db.CommitAsync();
        Engine.Defaults.WorkspaceDefaults.WriteAll(settings.TeamLeadDirectory, [new Engine.Defaults.TeamLeadFile(name, request.Content)]);
        return Results.NoContent();
    }

    private static string OfflineDirectory(ProjectSnapshot snapshot) =>
        snapshot.Setting(ProjectSettingNames.WorkItemsDirectory) ?? snapshot.Layout.WorkItems;

    private static string[] OfflineItems(ProjectSnapshot snapshot) =>
        Directory.Exists(OfflineDirectory(snapshot)) ? Directory.GetFiles(OfflineDirectory(snapshot), "*.md") : [];

    private static async Task<ProjectSnapshot?> ReadAsync(ProjectSession session, Database database, CancellationToken cancellationToken)
    {
        if (session.Project is not { } project)
        {
            return null;
        }

        await using var db = await database.ReadAsync(cancellationToken);
        return await ProjectStore.ReadAsync(db, project.Layout);
    }

    private static object Describe(ProjectSnapshot project, ProjectSession session) => new
    {
        project.Project.Key,
        project.Project.Name,
        project.Project.Root,
        session.Boot.Demo,
    };

    private static object View(ProjectSnapshot snapshot, ProjectSession session) => new
    {
        Project = Describe(snapshot, session),
        snapshot.Repositories,
        WorkItems = new { snapshot.WorkItems.Mode, snapshot.WorkItems.Provider, snapshot.WorkItems.Directory, snapshot.WorkItems.Repository },
        Integrations = Integrations.ToDictionary(
            name => name,
            name => snapshot.Integrations.GetValueOrDefault(name) is { } integration
                ? new { integration.Enabled, integration.Settings }
                : new { Enabled = false, Settings = JsonDocument.Parse("{}").RootElement }),
        snapshot.TeamLead,
        session.ChangesPending,
    };

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static IResult Invalid(string message) => Results.BadRequest(new { Message = message });

    private static IResult NoProject() => Results.Conflict(new { Message = "No project is open." });
}
