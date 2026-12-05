using TokyoWS.Runtime.Contract;
using TokyoWS.Runtime.Modules.Sandbox.Contract;
using TokyoWS.Runtime.Modules.Tools.Contract;
using TokyoWS.Runtime.Modules.Tools.Domain;

namespace TokyoWS.Runtime.Modules.Tools.Runners.TypeScript;

internal sealed class TypeScriptRunner(ISandbox sandbox) : IAnalysisRunner
{
    private static readonly string[] Allowed = ["npx tsc"];

    public string ToolId => "typescript";

    public async Task<EvidenceItem> RunAsync(string workingDirectory, CancellationToken cancellationToken)
    {
        var project = FindProject(workingDirectory);
        if (project is null)
        {
            return new EvidenceItem("analysis", "TypeScript analysis", "No tsconfig.json was found at the top two levels of the working copy.", ToolId);
        }

        var projectDirectory = Path.GetDirectoryName(Path.Combine(workingDirectory, project))!;
        var outcome = await sandbox.RunAsync(
            new CommandSpec("npx", ["tsc", "--noEmit", "--pretty", "false", "-p", "tsconfig.json"], projectDirectory, Allowed),
            cancellationToken);
        var diagnostics = DiagnosticParser.Parse(outcome.Output + "\n" + outcome.Error);
        var failure = outcome.Refusal ?? (outcome.TimedOut ? "Type checking timed out." : null);
        return new EvidenceItem(
            "analysis",
            $"TypeScript analysis of {project}",
            DiagnosticParser.Summarize("TypeScript", diagnostics, outcome.ExitCode, failure),
            ToolId);
    }

    internal static string? FindProject(string directory)
    {
        if (File.Exists(Path.Combine(directory, "tsconfig.json")))
        {
            return "tsconfig.json";
        }

        return Directory.EnumerateDirectories(directory)
            .Where(path => !Path.GetFileName(path).StartsWith('.') && Path.GetFileName(path) != "node_modules")
            .OrderBy(path => path, StringComparer.Ordinal)
            .Select(path => Path.Combine(path, "tsconfig.json"))
            .Where(File.Exists)
            .Select(path => Path.GetRelativePath(directory, path))
            .FirstOrDefault();
    }
}
