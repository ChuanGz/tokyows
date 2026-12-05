using TokyoWS.Connectors.Host;

namespace TokyoWS.Api.Engine.Defaults;

internal sealed record DefaultFiles(
    string FlowFile,
    string TeamFile,
    string SkillsDirectory,
    string? WorkItemsDirectory,
    string? WorkItemRepository,
    IReadOnlyList<RepositoryOptions> Repositories,
    string Provider,
    string Model,
    IReadOnlyList<DefaultFile> Files);

internal sealed record DefaultFile(string Path, string Text);

internal static class WorkspaceDefaults
{
    public const string CliDefaultModel = "default";

    private static readonly (string Provider, string Executable, string Model)[] Providers =
    [
        ("claude", "claude", "sonnet"),
        ("codex", "codex", CliDefaultModel),
        ("gemini", "agy", CliDefaultModel),
    ];

    public static DefaultFiles Resolve(string root, IConfiguration workspace, bool demo)
    {
        var files = new List<DefaultFile>();
        var folder = Path.Combine(root, "defaults");
        var (provider, model) = demo ? ("scripted", "goal-tracker-demo") : Detect();

        var flow = Path.Combine(folder, "flow.json");
        files.Add(new DefaultFile(flow, DefaultFlow.Json));
        var team = Path.Combine(folder, "team.json");
        files.Add(new DefaultFile(team, DefaultTeam.Template.Replace("{{provider}}", provider, StringComparison.Ordinal).Replace("{{model}}", model, StringComparison.Ordinal)));
        var skills = Path.Combine(folder, "skills");
        foreach (var (id, text) in DefaultSkills.All)
        {
            files.Add(new DefaultFile(Path.Combine(skills, id + ".md"), text));
        }

        foreach (var (relative, text) in TeamLeadMemory.Files)
        {
            files.Add(new DefaultFile(Path.Combine(root, relative), text));
        }

        var useSamples = workspace["WorkItems:Directory"] is null;
        var repositories = new List<RepositoryOptions>();
        string? workItems = null;
        if (useSamples)
        {
            workItems = Path.Combine(root, "workitems");
            foreach (var (key, text) in GoalTrackerWorkspace.WorkItems)
            {
                files.Add(new DefaultFile(Path.Combine(workItems, key + ".md"), text));
            }

            var sample = Path.Combine(root, "repositories", GoalTrackerWorkspace.RepositoryKey);
            foreach (var (relative, text) in GoalTrackerWorkspace.RepositoryFiles)
            {
                files.Add(new DefaultFile(Path.Combine(sample, relative), text));
            }

            var configured = workspace.GetSection("Repositories").GetChildren().Any(section =>
                string.Equals(section["Key"], GoalTrackerWorkspace.RepositoryKey, StringComparison.OrdinalIgnoreCase));
            if (!configured)
            {
                repositories.Add(new RepositoryOptions { Key = GoalTrackerWorkspace.RepositoryKey, LocalPath = sample });
            }
        }

        return new DefaultFiles(flow, team, skills, workItems, useSamples ? GoalTrackerWorkspace.RepositoryKey : null, repositories, provider, model, files);
    }

    private static (string Provider, string Model) Detect()
    {
        foreach (var (provider, executable, model) in Providers)
        {
            if (OnPath(executable))
            {
                return (provider, model);
            }
        }

        return ("scripted", "goal-tracker-demo");
    }

    private static bool OnPath(string executable)
    {
        var extensions = OperatingSystem.IsWindows()
            ? (Environment.GetEnvironmentVariable("PATHEXT") ?? ".EXE;.CMD;.BAT").Split(';', StringSplitOptions.RemoveEmptyEntries)
            : [string.Empty];
        var folders = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        return folders.Any(folder => extensions.Any(extension => File.Exists(Path.Combine(folder, executable + extension))));
    }

    public static void WriteMissing(IEnumerable<DefaultFile> files)
    {
        foreach (var file in files.Where(file => !File.Exists(file.Path)))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file.Path)!);
            File.WriteAllText(file.Path, file.Text.EndsWith('\n') ? file.Text : file.Text + "\n");
        }
    }
}
