using TokyoWS.Connectors.Contract;
using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Modules.Doctor.Contract;

namespace TokyoWS.Engine.Modules.Doctor.Domain;

internal sealed class EnvironmentDoctor(EngineOptions options, IConnectionProbe probe, TimeProvider clock) : IDoctor
{
    private static readonly (string Name, string Executable, bool Required, string Fix)[] ToolChecks =
    [
        (".NET SDK", "dotnet", true, "Install .NET 10 SDK and ensure 'dotnet' is on PATH."),
        ("Git", "git", true, "Install Git and ensure 'git' is on PATH."),
        ("Node.js", "node", false, "Install Node.js 20+ for web/office builds and TypeScript tooling."),
        ("Claude CLI", "claude", false, "Install Claude Code CLI if using Claude providers."),
        ("Codex CLI", "codex", false, "Install Codex CLI if using Codex providers."),
        ("Gemini / AGY CLI", "agy", false, "Install Antigravity CLI ('agy') if using Gemini providers."),
    ];

    public DoctorReport Run()
    {
        var checks = new List<DoctorCheck>();

        foreach (var tool in ToolChecks)
        {
            var found = FindOnPath(tool.Executable);
            checks.Add(found is not null
                ? new DoctorCheck("tools", tool.Name, CheckStatus.Ok, $"Found at {found}", null)
                : new DoctorCheck("tools", tool.Name, tool.Required ? CheckStatus.Error : CheckStatus.Warning, $"'{tool.Executable}' not found on PATH.", tool.Fix));
        }

        checks.Add(File.Exists(options.FlowFile)
            ? new DoctorCheck("workspace", "Flow file", CheckStatus.Ok, options.FlowFile, null)
            : new DoctorCheck("workspace", "Flow file", CheckStatus.Error, $"Missing flow file: {options.FlowFile}", "Check config/tokyows.json 'flow' path."));

        var dbDir = Path.GetDirectoryName(Path.GetFullPath(options.DatabasePath));
        checks.Add(!string.IsNullOrEmpty(dbDir) && Directory.Exists(dbDir)
            ? new DoctorCheck("workspace", "Database directory", CheckStatus.Ok, dbDir, null)
            : new DoctorCheck("workspace", "Database directory", CheckStatus.Warning, $"Directory will be created on first write: {dbDir}", null));

        if (!string.IsNullOrWhiteSpace(options.ReportsDirectory))
        {
            checks.Add(new DoctorCheck(
                "workspace",
                "Reports directory",
                CheckStatus.Ok,
                options.ReportsDirectory,
                null));
        }

        foreach (var connection in probe.Describe())
        {
            if (connection.Kind == ConnectionKind.Repository)
            {
                checks.Add(new DoctorCheck("repositories", connection.Name, CheckStatus.Ok, connection.Location, null));
                continue;
            }

            if (!connection.Enabled)
            {
                checks.Add(new DoctorCheck("connectors", connection.Name, CheckStatus.Ok, "Disabled in config.", null));
            }
            else if (!connection.TokenPresent)
            {
                checks.Add(new DoctorCheck("connectors", connection.Name, CheckStatus.Warning, $"Enabled ({connection.Location}) but token environment variable is unset.", $"Set the configured token environment variable for {connection.Name}."));
            }
            else
            {
                checks.Add(new DoctorCheck("connectors", connection.Name, CheckStatus.Ok, $"Configured ({connection.Location}).", null));
            }
        }

        var ready = checks.All(check => check.Status != CheckStatus.Error);
        return new DoctorReport(ready, checks, clock.GetUtcNow());
    }

    internal static string? FindOnPath(string command)
    {
        var pathEnv = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(pathEnv))
        {
            return null;
        }

        var extensions = OperatingSystem.IsWindows()
            ? new[] { ".exe", ".cmd", ".bat", "" }
            : new[] { "" };

        foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            foreach (var ext in extensions)
            {
                var candidate = Path.Combine(dir, command + ext);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }
}
