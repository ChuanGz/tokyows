using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TokyoWS.Runtime.Contract;
using TokyoWS.Runtime.Kernel;
using TokyoWS.Runtime.Modules.Attempts.Domain;
using TokyoWS.Runtime.Modules.Evaluation.Domain;
using TokyoWS.Runtime.Modules.Guidance.Domain;
using TokyoWS.Runtime.Modules.Metering.Contract;
using TokyoWS.Runtime.Modules.Metering.Domain;
using TokyoWS.Runtime.Modules.Profiles.Contract;
using TokyoWS.Runtime.Modules.Profiles.Domain;
using TokyoWS.Runtime.Modules.Prompts.Contract;
using TokyoWS.Runtime.Modules.Prompts.Domain;
using TokyoWS.Runtime.Modules.Providers.Adapters.Claude;
using TokyoWS.Runtime.Modules.Providers.Adapters.Codex;
using TokyoWS.Runtime.Modules.Providers.Adapters.Gemini;
using TokyoWS.Runtime.Modules.Providers.Adapters.Scripted;
using TokyoWS.Runtime.Modules.Providers.Contract;
using TokyoWS.Runtime.Modules.Providers.Domain;
using TokyoWS.Runtime.Modules.Refinement.Domain;
using TokyoWS.Runtime.Modules.Repositories.Domain;
using TokyoWS.Runtime.Modules.Sandbox.Contract;
using TokyoWS.Runtime.Modules.Sandbox.Domain;
using TokyoWS.Runtime.Modules.Skills.Contract;
using TokyoWS.Runtime.Modules.Skills.Domain;
using TokyoWS.Runtime.Modules.StandIn.Domain;
using TokyoWS.Runtime.Modules.Tools.Contract;
using TokyoWS.Runtime.Modules.Tools.Domain;
using TokyoWS.Runtime.Modules.Tools.Runners.Roslyn;
using TokyoWS.Runtime.Modules.Tools.Runners.TypeScript;

namespace TokyoWS.Runtime.Host;

public static class RuntimeRegistration
{
    public static IServiceCollection AddTokyoRuntime(this IServiceCollection services, RuntimeOptions options)
    {
        services.AddSingleton(options);
        services.AddSingleton<IProcessRunner, ProcessRunner>();
        services.AddSingleton<ScriptedResponses>();

        services.AddSingleton<IProfiles, Profiles>();
        services.AddSingleton<ISkillLibrary, SkillLibrary>();
        services.AddSingleton<IPromptBuilder, PromptBuilder>();
        services.AddSingleton<ISandbox, Sandbox>();
        services.AddSingleton<IMetering, Metering>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IQuotaReader, QuotaReader>();

        services.AddSingleton<IModelProvider, ClaudeCliProvider>();
        services.AddSingleton<IModelProvider, CodexCliProvider>();
        services.AddSingleton<IModelProvider, GeminiCliProvider>();
        services.AddSingleton<IModelProvider, ScriptedProvider>();
        services.AddSingleton<IModelGateway, ModelGateway>();

        services.AddSingleton<IAnalysisRunner, RoslynRunner>();
        services.AddSingleton<IAnalysisRunner, TypeScriptRunner>();
        services.AddSingleton<IAnalysisTools, AnalysisTools>();

        services.AddSingleton<ITeamDirectory, TeamDirectory>();
        services.AddSingleton<IProviderPool, ProviderPool>();
        services.AddSingleton<IAttemptRunner, AttemptRunner>();
        services.AddSingleton<IGuidanceAdvisor, GuidanceAdvisor>();
        services.AddSingleton<IRefinementAnalyst, RefinementAnalyst>();
        services.AddSingleton<IRepositoryAdvisor, RepositoryAdvisor>();
        services.AddSingleton<IProposalJudge, ProposalJudge>();
        services.AddSingleton<IOperatorStandIn, OperatorStandIn>();
        return services;
    }
}
