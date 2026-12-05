using System.Text.Json;
using TokyoWS.Runtime.Contract;
using TokyoWS.Runtime.Host;
using TokyoWS.Runtime.Kernel;
using TokyoWS.Runtime.Modules.Metering.Contract;
using TokyoWS.Runtime.Modules.Profiles.Contract;
using TokyoWS.Runtime.Modules.Prompts.Contract;
using TokyoWS.Runtime.Modules.Providers.Contract;
using TokyoWS.Runtime.Modules.Skills.Contract;

namespace TokyoWS.Runtime.Modules.Guidance.Domain;

internal sealed class GuidanceAdvisor(
    RuntimeOptions options,
    IProfiles profiles,
    ISkillLibrary skills,
    IPromptBuilder prompts,
    IModelGateway models,
    IMetering metering) : IGuidanceAdvisor
{
    public async Task<GuidanceReply> AdviseAsync(GuidanceRequest request, CancellationToken cancellationToken)
    {
        var profile = profiles.Resolve(request.Advisor, RoleKeys.TeamLead);
        if (profile is null)
        {
            return Unavailable(request, "No Team Lead Agent is configured.", []);
        }

        var scope = $"{request.RunId}:guidance:{Guid.NewGuid():N}";
        var scratch = Path.Combine(options.ScratchDirectory, scope.Replace(':', '_'));
        Directory.CreateDirectory(scratch);

        var prompt = prompts.ForGuidance(profile, skills.Resolve(profile.RoleKey, request.Skills, profile.Skills), profiles.ReadMemory(profile), request);
        var response = await models.InvokeAsync(
            new ModelCall(metering.NextCallRef(scope), profile.Provider, profile.Model, profile.Effort, prompt.Prompt, prompt.OutputSchemaJson, scratch, AccessMode.ReadOnly, [], options.AttemptTimeout, $"{RoleKeys.TeamLead}/guidance"),
            cancellationToken);

        if (!response.Succeeded || response.StructuredJson is null)
        {
            return Unavailable(request, $"The Team Lead could not answer: {response.Error}", [response.Usage]);
        }

        try
        {
            var output = JsonSerializer.Deserialize<GuidanceOutput>(response.StructuredJson, RuntimeJson.Options);
            if (output is null)
            {
                return Unavailable(request, "The Team Lead's answer was empty.", [response.Usage]);
            }

            var verdict = output.Verdict switch
            {
                "approve" => ProposalVerdict.Approve,
                "revise" => ProposalVerdict.Revise,
                "reject" => ProposalVerdict.Reject,
                _ => (ProposalVerdict?)null,
            };

            return new GuidanceReply(
                request.RequestType,
                (output.Options ?? []).OrderBy(option => option.Rank).Select(option => new GuidanceOption(option.Rank, option.Option ?? string.Empty, option.Rationale ?? string.Empty)).ToList(),
                request.RequestType == RequestType.ProposalDecision ? verdict ?? ProposalVerdict.Revise : null,
                output.RecommendedNextStep ?? string.Empty,
                output.Rationale ?? string.Empty,
                output.UnderstandingCheck,
                [response.Usage]);
        }
        catch (JsonException exception)
        {
            return Unavailable(request, $"The Team Lead's answer did not follow the schema: {exception.Message}", [response.Usage]);
        }
    }

    private static GuidanceReply Unavailable(GuidanceRequest request, string reason, IReadOnlyList<UsageRecord> usage) =>
        new(request.RequestType, [], null, "Raise the blocker to the operator.", reason, null, usage);

    private sealed record GuidanceOutput(string? UnderstandingCheck, List<OptionOutput>? Options, string? Verdict, string? RecommendedNextStep, string? Rationale);

    private sealed record OptionOutput(int Rank, string? Option, string? Rationale);
}
