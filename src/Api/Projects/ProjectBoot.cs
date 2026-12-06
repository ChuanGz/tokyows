using TokyoWS.Api.Engine.Defaults;

namespace TokyoWS.Api.Projects;

internal sealed record BootState(string DataDirectory, string ProjectsParent, ProjectRegistry Registry, ProjectSnapshot? Project, bool Demo);

internal static class ProjectBoot
{
    public const string DemoKey = "DEMO";
    private const string SolutionFile = "TokyoWS.slnx";

    public static async Task<BootState> LoadAsync(IConfiguration configuration, string contentRoot, TimeProvider clock, CancellationToken cancellationToken)
    {
        var home = FindHome(contentRoot) ?? FindHome(AppContext.BaseDirectory);
        var data = Path.GetFullPath(configuration["Data:Directory"]
            ?? (home is null ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TokyoWS") : Path.Combine(home, "data")));
        var parent = configuration["Projects:Parent"]
            ?? (home is null ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "TokyoWS") : Path.GetDirectoryName(home)!);
        var registry = new ProjectRegistry(Path.Combine(data, "projects.json"));
        var demo = configuration.GetSection("Workspace").GetValue("Demo", false);
        if (demo)
        {
            return new BootState(data, parent, registry, await DemoAsync(Path.Combine(data, "demo"), clock, cancellationToken), Demo: true);
        }

        var root = configuration["Project:Root"] ?? registry.Current()?.Root;
        var project = root is not null && ProjectLayout.Exists(root)
            ? await ProjectStore.LoadAsync(ProjectLayout.For(root), cancellationToken)
            : null;
        return new BootState(data, parent, registry, project, Demo: false);
    }

    public static Task<ProjectSnapshot> CreateAsync(ProjectLayout layout, string key, string name, TimeProvider clock, CancellationToken cancellationToken) =>
        ProjectStore.CreateAsync(layout, key, name, TeamLeadMemory.Documents, clock.GetUtcNow(), cancellationToken);

    private static async Task<ProjectSnapshot> DemoAsync(string root, TimeProvider clock, CancellationToken cancellationToken)
    {
        var layout = ProjectLayout.For(root);
        await CreateAsync(layout, DemoKey, "Goal Tracker demo", clock, cancellationToken);
        var sample = Path.Combine(layout.Repositories, GoalTrackerWorkspace.RepositoryKey);
        WorkspaceDefaults.WriteMissing(GoalTrackerWorkspace.WorkItems.Select(item => new DefaultFile(Path.Combine(layout.WorkItems, item.Key + ".md"), item.Value)));
        WorkspaceDefaults.WriteMissing(GoalTrackerWorkspace.RepositoryFiles.Select(file => new DefaultFile(Path.Combine(sample, file.Key), file.Value)));
        using var database = new TokyoWS.Engine.Infra.Database(layout.Database);
        await using (var session = await database.BeginAsync(cancellationToken))
        {
            var now = clock.GetUtcNow();
            await ProjectStore.SaveRepositoryAsync(session, new ProjectRepository(GoalTrackerWorkspace.RepositoryKey, sample, null, Direct: false), now);
            await ProjectStore.SaveSettingAsync(session, ProjectSettingNames.WorkItemsRepository, GoalTrackerWorkspace.RepositoryKey, now);
            await session.CommitAsync();
        }

        return await ProjectStore.LoadAsync(layout, cancellationToken);
    }

    private static string? FindHome(string start)
    {
        for (var directory = new DirectoryInfo(Path.GetFullPath(start)); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, SolutionFile)))
            {
                return directory.FullName;
            }
        }

        return null;
    }
}
