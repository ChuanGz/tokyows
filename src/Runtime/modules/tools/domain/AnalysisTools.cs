using System.Text;
using System.Text.RegularExpressions;
using TokyoWS.Runtime.Contract;
using TokyoWS.Runtime.Modules.Tools.Contract;

namespace TokyoWS.Runtime.Modules.Tools.Domain;

internal sealed class AnalysisTools(IEnumerable<IAnalysisRunner> runners) : IAnalysisTools
{
    private readonly Dictionary<string, IAnalysisRunner> byId = runners.ToDictionary(runner => runner.ToolId, StringComparer.OrdinalIgnoreCase);

    public bool Exists(string toolId) => byId.ContainsKey(toolId);

    public Task<EvidenceItem> RunAsync(string toolId, string workingDirectory, CancellationToken cancellationToken) =>
        byId.TryGetValue(toolId, out var runner)
            ? runner.RunAsync(workingDirectory, cancellationToken)
            : Task.FromResult(new EvidenceItem("analysis", $"{toolId} analysis", $"Tool '{toolId}' is not supported.", toolId));
}

internal sealed record Diagnostic(string File, int Line, int Column, string Severity, string Code, string Message);

internal static partial class DiagnosticParser
{
    [GeneratedRegex(@"^(?<file>.+?)\((?<line>\d+),(?<col>\d+)\):\s+(?<sev>error|warning|info)\s+(?<code>[A-Za-z]+\d+):\s+(?<msg>.*?)(\s+\[[^\]]+\])?$", RegexOptions.Multiline)]
    private static partial Regex Pattern();

    public static IReadOnlyList<Diagnostic> Parse(string output) =>
        Pattern().Matches(output)
            .Select(match => new Diagnostic(
                match.Groups["file"].Value.Trim(),
                int.Parse(match.Groups["line"].Value, System.Globalization.CultureInfo.InvariantCulture),
                int.Parse(match.Groups["col"].Value, System.Globalization.CultureInfo.InvariantCulture),
                match.Groups["sev"].Value,
                match.Groups["code"].Value,
                match.Groups["msg"].Value.Trim()))
            .Distinct()
            .ToList();

    public static string Summarize(string tool, IReadOnlyList<Diagnostic> diagnostics, int exitCode, string? failure)
    {
        var builder = new StringBuilder();
        var errors = diagnostics.Count(diagnostic => diagnostic.Severity == "error");
        var warnings = diagnostics.Count(diagnostic => diagnostic.Severity == "warning");
        builder.Append(System.Globalization.CultureInfo.InvariantCulture, $"{tool}: {errors} error(s), {warnings} warning(s), exit code {exitCode}.");
        if (failure is not null)
        {
            builder.Append(' ').Append(failure);
        }

        foreach (var diagnostic in diagnostics.OrderBy(diagnostic => diagnostic.Severity == "error" ? 0 : 1).Take(50))
        {
            builder.AppendLine();
            builder.Append(System.Globalization.CultureInfo.InvariantCulture, $"- {diagnostic.Severity} {diagnostic.Code} {diagnostic.File}({diagnostic.Line},{diagnostic.Column}): {diagnostic.Message}");
        }

        return builder.ToString();
    }
}
