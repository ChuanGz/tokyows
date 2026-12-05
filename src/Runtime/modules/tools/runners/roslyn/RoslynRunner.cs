using TokyoWS.Runtime.Contract;
using TokyoWS.Runtime.Modules.Sandbox.Contract;
using TokyoWS.Runtime.Modules.Tools.Contract;
using TokyoWS.Runtime.Modules.Tools.Domain;

namespace TokyoWS.Runtime.Modules.Tools.Runners.Roslyn;

internal sealed class RoslynRunner(ISandbox sandbox) : IAnalysisRunner
{
    private static readonly string[] Allowed = ["dotnet build"];

    public string ToolId => "roslyn";

    public async Task<EvidenceItem> RunAsync(string workingDirectory, CancellationToken cancellationToken)
    {
        var target = FindBuildTarget(workingDirectory);
        if (target is null)
        {
            return new EvidenceItem("analysis", "Roslyn analysis", "No .slnx, .sln, or .csproj file was found at the top two levels of the working copy.", ToolId);
        }

        var outcome = await sandbox.RunAsync(
            new CommandSpec("dotnet", ["build", target, "-nologo", "-v:q", "-clp:NoSummary"], workingDirectory, Allowed),
            cancellationToken);
        var diagnostics = DiagnosticParser.Parse(outcome.Output + "\n" + outcome.Error);
        var failure = outcome.Refusal ?? (outcome.TimedOut ? "The build timed out." : null);
        return new EvidenceItem(
            "analysis",
            $"Roslyn analysis of {Path.GetFileName(target)}",
            DiagnosticParser.Summarize("Roslyn", diagnostics, outcome.ExitCode, failure),
            ToolId);
    }

    internal static string? FindBuildTarget(string directory)
    {
        foreach (var pattern in new[] { "*.slnx", "*.sln", "*.csproj" })
        {
            var match = Directory.EnumerateFiles(directory, pattern, SearchOption.TopDirectoryOnly).OrderBy(path => path, StringComparer.Ordinal).FirstOrDefault();
            if (match is not null)
            {
                return Path.GetFileName(match);
            }
        }

        foreach (var child in Directory.EnumerateDirectories(directory).Where(path => !Path.GetFileName(path).StartsWith('.')).OrderBy(path => path, StringComparer.Ordinal))
        {
            var project = Directory.EnumerateFiles(child, "*.csproj", SearchOption.TopDirectoryOnly).FirstOrDefault();
            if (project is not null)
            {
                return Path.GetRelativePath(directory, project);
            }
        }

        return null;
    }
}
