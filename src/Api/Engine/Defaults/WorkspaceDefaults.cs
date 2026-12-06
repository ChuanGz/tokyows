namespace TokyoWS.Api.Engine.Defaults;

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

    public static (string Provider, string Model) Detect()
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

    public static string Team(string provider, string model) =>
        DefaultTeam.Template.Replace("{{provider}}", provider, StringComparison.Ordinal).Replace("{{model}}", model, StringComparison.Ordinal);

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

    public static void WriteAll(string folder, IEnumerable<TeamLeadFile> files)
    {
        Directory.CreateDirectory(folder);
        foreach (var file in files)
        {
            var path = Path.GetFullPath(Path.Combine(folder, Path.GetFileName(file.Name)));
            File.WriteAllText(path, file.Content.EndsWith('\n') ? file.Content : file.Content + "\n");
        }
    }
}

internal sealed record TeamLeadFile(string Name, string Content);
