using System.Text.Json;
using TokyoWS.Runtime.Contract;
using TokyoWS.Runtime.Host;
using TokyoWS.Runtime.Kernel;
using TokyoWS.Runtime.Modules.Metering.Contract;
using TokyoWS.Runtime.Modules.Profiles.Contract;
using TokyoWS.Runtime.Modules.Prompts.Contract;
using TokyoWS.Runtime.Modules.Providers.Contract;
using TokyoWS.Runtime.Modules.Skills.Contract;

namespace TokyoWS.Runtime.Modules.Refinement.Domain;

internal sealed class RefinementAnalyst(
    RuntimeOptions options,
    IProfiles profiles,
    ISkillLibrary skills,
    IPromptBuilder prompts,
    IModelGateway models,
    IMetering metering) : IRefinementAnalyst
{
    public const string ScriptKey = $"{RoleKeys.Analyst}/refinement";

    public async Task<RefinementReply> RefineAsync(RefinementRequest request, CancellationToken cancellationToken)
    {
        var profile = profiles.Resolve(request.Agent, RoleKeys.Analyst);
        if (profile is null)
        {
            return new RefinementReply(null, "No Analyst Agent is configured.", request.Model ?? string.Empty, request.Effort ?? string.Empty, []);
        }

        var model = string.IsNullOrWhiteSpace(request.Model) ? profile.Model : request.Model;
        var effort = string.IsNullOrWhiteSpace(request.Effort) ? profile.Effort : request.Effort;
        var scope = $"refinement:{request.RefinementId}";
        var scratch = Path.Combine(options.ScratchDirectory, scope.Replace(':', '_'));
        Directory.CreateDirectory(scratch);

        var prompt = prompts.ForRefinement(profile, skills.Resolve(profile.RoleKey, request.Skills, profile.Skills), request);
        var response = await models.InvokeAsync(
            new ModelCall(metering.NextCallRef(scope), profile.Provider, model, effort, prompt.Prompt, prompt.OutputSchemaJson, scratch, AccessMode.ReadOnly, [], options.AttemptTimeout, ScriptKey),
            cancellationToken);

        if (!response.Succeeded || response.StructuredJson is null)
        {
            return new RefinementReply(null, $"The Analyst could not refine {request.IssueKey}: {response.Error}", model, effort, [response.Usage]);
        }

        try
        {
            var report = Parse(response.StructuredJson, out var problem);
            return new RefinementReply(report, problem, model, effort, [response.Usage]);
        }
        catch (JsonException exception)
        {
            return new RefinementReply(null, $"The refinement did not follow the schema: {exception.Message}", model, effort, [response.Usage]);
        }
    }

    internal static RefinementReport? Parse(string json, out string? problem)
    {
        var output = JsonSerializer.Deserialize<Output>(json, RuntimeJson.Options);
        problem = null;
        if (output is null || !RefinementVerdicts.All.Contains(output.Verdict))
        {
            problem = $"The refinement verdict '{output?.Verdict}' is not one of {string.Join(", ", RefinementVerdicts.All)}.";
            return null;
        }

        var findings = (output.Findings ?? []).Select(finding => new RefinementFinding(finding.Category ?? string.Empty, finding.Severity ?? "medium", finding.Text ?? string.Empty)).ToList();
        var unknown = findings.FirstOrDefault(finding => !RefinementCategories.All.Contains(finding.Category));
        if (unknown is not null)
        {
            problem = $"The finding category '{unknown.Category}' is not one of {string.Join(", ", RefinementCategories.All)}.";
            return null;
        }

        return new RefinementReport(
            output.Verdict!,
            output.Summary ?? string.Empty,
            findings,
            Clean(output.QuestionsForPo),
            Clean(output.SuggestedCriteria));
    }

    private static List<string> Clean(List<string>? values) => (values ?? []).Select(value => value.Trim()).Where(value => value.Length > 0).ToList();

    private sealed record Output(string? Verdict, string? Summary, List<FindingOutput>? Findings, List<string>? QuestionsForPo, List<string>? SuggestedCriteria);

    private sealed record FindingOutput(string? Category, string? Severity, string? Text);
}
