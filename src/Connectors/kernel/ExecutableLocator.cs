namespace TokyoWS.Connectors.Kernel;

/// <summary>Resolves a bare command name to an absolute path so a process never starts from a relative or working-directory lookup.</summary>
internal static class ExecutableLocator
{
    public static string? Find(string name) => Find(name, Environment.GetEnvironmentVariable("PATH"));

    public static string? Find(string name, string? searchPath)
    {
        var names = OperatingSystem.IsWindows() ? new[] { name + ".exe", name + ".cmd" } : new[] { name };
        foreach (var directory in (searchPath ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!Path.IsPathRooted(directory))
            {
                continue;
            }

            foreach (var file in names)
            {
                var candidate = Path.GetFullPath(Path.Combine(directory, file));
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }
}
