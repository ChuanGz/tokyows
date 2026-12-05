using TokyoWS.Runtime.Contract;
using TokyoWS.Runtime.Modules.Profiles.Contract;
using TokyoWS.Runtime.Modules.Skills.Contract;

namespace TokyoWS.Runtime.Modules.Prompts.Contract;

public sealed record PromptPackage(string Prompt, string OutputSchemaJson);

public interface IPromptBuilder
{
    PromptPackage ForAttempt(AgentProfile profile, IReadOnlyList<Skill> skills, AttemptRequest request);

    PromptPackage ForAnswer(AgentProfile profile, IReadOnlyList<Skill> skills, QuestionRequest request);

    PromptPackage ForRefinement(AgentProfile profile, IReadOnlyList<Skill> skills, RefinementRequest request);

    PromptPackage ForEvaluation(AgentProfile profile, IReadOnlyList<Skill> skills, EvaluationRequest request);

    PromptPackage ForGuidance(AgentProfile profile, IReadOnlyList<Skill> skills, IReadOnlyList<(string Path, string? Content)> memory, GuidanceRequest request);
}
