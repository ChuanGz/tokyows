namespace TokyoWS.Api.Projects;

internal sealed record ProjectLayout(string Root)
{
    public const string DatabaseFile = "project.db";

    public string Database => Path.Combine(Root, DatabaseFile);

    public string Repositories => Path.Combine(Root, "repos");

    public string WorkItems => Path.Combine(Root, "work-items");

    public static ProjectLayout For(string root) => new(Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)));

    public static bool Exists(string root) => File.Exists(Path.Combine(root, DatabaseFile));

    public void Create()
    {
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(Repositories);
        Directory.CreateDirectory(WorkItems);
    }

    public static string RuntimeRoot(string key) => Path.Combine(Path.GetTempPath(), "tokyows", key);
}
