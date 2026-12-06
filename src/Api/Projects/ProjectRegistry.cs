using System.Text.Json;
using System.Text.RegularExpressions;

namespace TokyoWS.Api.Projects;

internal sealed record RegisteredProject(string Key, string Name, string Root, DateTimeOffset? LastOpenedAt);

internal sealed record ProjectList(string? Current, IReadOnlyList<RegisteredProject> Projects);

internal sealed partial class ProjectRegistry(string path)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly Lock gate = new();

    [GeneratedRegex("^[A-Z][A-Z0-9]{1,9}$")]
    private static partial Regex KeyPattern();

    public string Path { get; } = path;

    public static bool IsValidKey(string? key) => key is not null && KeyPattern().IsMatch(key);

    public ProjectList Read()
    {
        lock (gate)
        {
            if (!File.Exists(Path))
            {
                return new ProjectList(null, []);
            }

            var list = JsonSerializer.Deserialize<ProjectList>(File.ReadAllText(Path), Json);
            return list is null ? new ProjectList(null, []) : list with { Projects = list.Projects ?? [] };
        }
    }

    public RegisteredProject? Current()
    {
        var list = Read();
        return list.Projects.FirstOrDefault(project => string.Equals(project.Key, list.Current, StringComparison.Ordinal));
    }

    public RegisteredProject? Find(string key) =>
        Read().Projects.FirstOrDefault(project => string.Equals(project.Key, key, StringComparison.Ordinal));

    public void Open(RegisteredProject project, DateTimeOffset now)
    {
        lock (gate)
        {
            var list = Read();
            var opened = project with { LastOpenedAt = now };
            var projects = list.Projects
                .Where(item => !string.Equals(item.Key, project.Key, StringComparison.Ordinal))
                .Append(opened)
                .OrderBy(item => item.Key, StringComparer.Ordinal)
                .ToList();
            Write(new ProjectList(project.Key, projects));
        }
    }

    public void Forget(string key)
    {
        lock (gate)
        {
            var list = Read();
            var projects = list.Projects.Where(item => !string.Equals(item.Key, key, StringComparison.Ordinal)).ToList();
            Write(new ProjectList(string.Equals(list.Current, key, StringComparison.Ordinal) ? null : list.Current, projects));
        }
    }

    private void Write(ProjectList list)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        var temporary = Path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(list, Json) + "\n");
        File.Move(temporary, Path, overwrite: true);
    }
}
