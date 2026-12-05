using System.Text.Json;
using TokyoWS.Runtime.Contract;
using TokyoWS.Runtime.Host;
using TokyoWS.Runtime.Kernel;
using TokyoWS.Runtime.Modules.Metering.Contract;
using TokyoWS.Runtime.Modules.Profiles.Contract;
using TokyoWS.Runtime.Modules.Prompts.Contract;
using TokyoWS.Runtime.Modules.Providers.Contract;
using TokyoWS.Runtime.Modules.Skills.Contract;

namespace TokyoWS.Runtime.Modules.Evaluation.Domain;

internal sealed class ProposalJudge(
    RuntimeOptions options,
    IProfiles profiles,
    ISkillLibrary skills,
    IPromptBuilder prompts,
    IModelGateway models,
    IMetering metering) : IProposalJudge
{
    public const string ScriptKey = $"{RoleKeys.TeamLead}/evaluation";

    public async Task<EvaluationReply> CompareAsync(EvaluationRequest request, CancellationToken cancellationToken)
    {
        var profile = profiles.Resolve(request.Judge, RoleKeys.TeamLead);
        if (profile is null)
        {
            return new EvaluationReply(null, "No Team Lead Agent is configured to evaluate proposals.", []);
        }

        var scope = $"growth:{request.ProposalId}";
        var scratch = Path.Combine(options.ScratchDirectory, scope.Replace(':', '_'));
        Directory.CreateDirectory(scratch);

        var prompt = prompts.ForEvaluation(profile, skills.Resolve(profile.RoleKey, request.Skills, profile.Skills), request);
        var response = await models.InvokeAsync(
            new ModelCall(metering.NextCallRef(scope), profile.Provider, profile.Model, profile.Effort, prompt.Prompt, prompt.OutputSchemaJson, scratch, AccessMode.ReadOnly, [], options.AttemptTimeout, ScriptKey),
            cancellationToken);

        if (!response.Succeeded || response.StructuredJson is null)
        {
            return new EvaluationReply(null, $"The evaluation could not run: {response.Error}", [response.Usage]);
        }

        try
        {
            var result = Parse(response.StructuredJson, request.Rubric.Count, out var problem);
            return new EvaluationReply(result, problem, [response.Usage]);
        }
        catch (JsonException exception)
        {
            return new EvaluationReply(null, $"The evaluation did not follow the schema: {exception.Message}", [response.Usage]);
        }
    }

    internal static EvaluationResult? Parse(string json, int rubricItems, out string? problem)
    {
        var output = JsonSerializer.Deserialize<Output>(json, RuntimeJson.Options);
        problem = null;
        if (output is null || !EvaluationVerdicts.All.Contains(output.Verdict))
        {
            problem = $"The evaluation verdict '{output?.Verdict}' is not one of {string.Join(", ", EvaluationVerdicts.All)}.";
            return null;
        }

        var before = output.BeforeScores ?? [];
        var after = output.AfterScores ?? [];
        if (before.Count != rubricItems || after.Count != rubricItems || before.Concat(after).Any(score => score is < 1 or > 5))
        {
            problem = $"The evaluation must score each of the {rubricItems} rubric items from 1 to 5, before and after.";
            return null;
        }

        return new EvaluationResult(output.Verdict!, before, after, output.Rationale ?? string.Empty, (output.Risks ?? []).Where(risk => !string.IsNullOrWhiteSpace(risk)).ToList());
    }

    private sealed record Output(string? Verdict, List<int>? BeforeScores, List<int>? AfterScores, string? Rationale, List<string>? Risks);
}
