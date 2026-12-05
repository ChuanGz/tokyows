using System.Globalization;
using System.Text;
using System.Text.Json;
using TokyoWS.Runtime.Contract;
using TokyoWS.Runtime.Host;
using TokyoWS.Runtime.Kernel;
using TokyoWS.Runtime.Modules.Metering.Contract;
using TokyoWS.Runtime.Modules.Profiles.Contract;
using TokyoWS.Runtime.Modules.Providers.Contract;

namespace TokyoWS.Runtime.Modules.StandIn.Domain;

internal sealed class OperatorStandIn(RuntimeOptions options, IModelGateway models, IMetering metering) : IOperatorStandIn
{
    public const string ScriptKey = "operator/stand-in";
    private const string TeamLeadPackFolder = "config/team-lead";
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(10);

    private const string Schema = """
        {"type":"object","additionalProperties":false,
         "required":["direction","choice","rationale","sources","confidence","needsOperator","operatorQuestion"],
         "properties":{
           "direction":{"type":"string"},
           "choice":{"type":["string","null"]},
           "rationale":{"type":"string"},
           "sources":{"type":"array","items":{"type":"string"}},
           "confidence":{"type":"string","enum":["high","medium","low"]},
           "needsOperator":{"type":"boolean"},
           "operatorQuestion":{"type":["string","null"]}}}
        """;

    public async Task<StandInReply> AnswerAsync(StandInRequest request, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(request.KnowledgeDirectory))
        {
            return new StandInReply(null, $"The knowledge folder '{request.KnowledgeDirectory}' does not exist.", []);
        }

        var response = await models.InvokeAsync(
            new ModelCall(metering.NextCallRef($"standin:{request.Id}"), request.Provider, request.Model, request.Effort, Prompt(request), Schema, request.KnowledgeDirectory, AccessMode.ReadOnly, [], Timeout, ScriptKey),
            cancellationToken);
        if (!response.Succeeded || response.StructuredJson is null)
        {
            return new StandInReply(null, $"The Operator stand-in could not answer: {response.Error}", [response.Usage]);
        }

        try
        {
            var answer = Parse(response.StructuredJson, out var problem);
            return new StandInReply(answer, problem, [response.Usage]);
        }
        catch (JsonException exception)
        {
            return new StandInReply(null, $"The stand-in's answer did not follow the schema: {exception.Message}", [response.Usage]);
        }
    }

    internal static StandInAnswer? Parse(string json, out string? problem)
    {
        var output = JsonSerializer.Deserialize<Output>(json, RuntimeJson.Options);
        problem = null;
        if (output is null || string.IsNullOrWhiteSpace(output.Direction))
        {
            problem = "The stand-in gave no direction.";
            return null;
        }

        var confidence = output.Confidence is "high" or "medium" or "low" ? output.Confidence : "low";
        return new StandInAnswer(
            output.Direction.Trim(),
            string.IsNullOrWhiteSpace(output.Choice) ? null : output.Choice.Trim(),
            output.Rationale?.Trim() ?? string.Empty,
            (output.Sources ?? []).Where(source => !string.IsNullOrWhiteSpace(source)).Select(source => source.Trim()).ToList(),
            confidence,
            output.NeedsOperator,
            string.IsNullOrWhiteSpace(output.OperatorQuestion) ? null : output.OperatorQuestion.Trim());
    }

    private string Prompt(StandInRequest request)
    {
        var text = new StringBuilder();
        text.AppendLine("You are the operator stand-in for the TokyoWS team.");
        text.AppendLine("Base your answer on the team principles, decision examples, and the configured knowledge base.");
        text.AppendLine();
        text.AppendLine("# How to research");
        text.AppendLine("- Read AGENTS.md in the current folder first and follow its evidence rules: no invented content, cite real ids.");
        text.AppendLine("- Consult the configured knowledge base and cite the sources you use.");
        text.AppendLine("- Do not change any file and do not run commands. You only answer.");
        text.AppendLine();

        var pack = Path.Combine(options.RootDirectory, TeamLeadPackFolder);
        if (Directory.Exists(pack))
        {
            foreach (var file in Directory.EnumerateFiles(pack, "*.md").Order(StringComparer.Ordinal))
            {
                text.AppendLine(CultureInfo.InvariantCulture, $"# Team reference: {Path.GetFileName(file)}");
                text.AppendLine(File.ReadAllText(file).Trim());
                text.AppendLine();
            }
        }

        text.AppendLine(CultureInfo.InvariantCulture, $"# {(request.Kind == "decision" ? "Decision requested by an Agent" : "Alert that stopped the run")}");
        text.AppendLine(CultureInfo.InvariantCulture, $"Work item: {request.WorkItem}");
        text.AppendLine(request.Question.Trim());
        text.AppendLine();
        text.AppendLine(request.Context.Trim());
        if (request.Options.Count > 0)
        {
            text.AppendLine();
            text.AppendLine("Options offered:");
            foreach (var option in request.Options)
            {
                text.AppendLine(CultureInfo.InvariantCulture, $"- {option}");
            }
        }

        if (request.Recommendation is not null)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"The Agent recommends: {request.Recommendation}");
        }

        text.AppendLine("""

            # How to reply
            - "direction": what the team should do next, as the operator would tell the Agent, in two to five sentences. Be concrete: name files, commands, or rules.
            - "choice": for a decision, the option you choose (copy its text) or a short answer; null for an alert.
            - "sources": knowledge keys, Jira keys, ADRs, or files you actually used. Empty when you used none.
            - "confidence": high only when a cited source settles it.
            - "needsOperator": true when the answer changes a business rule or scope, is costly to reverse, conflicts with an ADR, or needs a permission, credential, or system access to be granted. Still give your best direction, and say in "operatorQuestion" what the operator must decide.
            - Never suggest widening an Agent's permissions or handing the work to a more privileged Agent as something the team can do itself; that is always for the operator.
            """);
        return text.ToString();
    }

    private sealed record Output(string? Direction, string? Choice, string? Rationale, List<string>? Sources, string? Confidence, bool NeedsOperator, string? OperatorQuestion);
}
