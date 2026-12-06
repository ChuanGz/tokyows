using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TokyoWS.Connectors.Contract;
using TokyoWS.Engine.Modules.Alerts.Contract;
using TokyoWS.Engine.Modules.Alerts.Domain;
using TokyoWS.Engine.Modules.Alerts.Store;
using TokyoWS.Engine.Modules.Assignments.Contract;
using TokyoWS.Engine.Modules.Assignments.Domain;
using TokyoWS.Engine.Modules.Connections.Contract;
using TokyoWS.Engine.Modules.Connections.Domain;
using TokyoWS.Engine.Modules.Connections.Store;
using TokyoWS.Engine.Modules.Controls.Contract;
using TokyoWS.Engine.Modules.Controls.Domain;
using TokyoWS.Engine.Modules.Crew.Contract;
using TokyoWS.Engine.Modules.Crew.Domain;
using TokyoWS.Engine.Modules.Crew.Store;
using TokyoWS.Engine.Modules.Decisions.Contract;
using TokyoWS.Engine.Modules.Decisions.Domain;
using TokyoWS.Engine.Modules.Decisions.Store;
using TokyoWS.Engine.Modules.Doctor.Contract;
using TokyoWS.Engine.Modules.Doctor.Domain;
using TokyoWS.Engine.Modules.Escalations.Contract;
using TokyoWS.Engine.Modules.Escalations.Domain;
using TokyoWS.Engine.Modules.Escalations.Store;
using TokyoWS.Engine.Modules.Evidence.Contract;
using TokyoWS.Engine.Modules.Evidence.Store;
using TokyoWS.Engine.Modules.Flows.Contract;
using TokyoWS.Engine.Modules.Flows.Domain;
using TokyoWS.Engine.Modules.Flows.Store;
using TokyoWS.Engine.Modules.Gates.Contract;
using TokyoWS.Engine.Modules.Gates.Domain;
using TokyoWS.Engine.Modules.Gates.Store;
using TokyoWS.Engine.Modules.Growth.Contract;
using TokyoWS.Engine.Modules.Growth.Domain;
using TokyoWS.Engine.Modules.Growth.Store;
using TokyoWS.Engine.Modules.Handoffs.Contract;
using TokyoWS.Engine.Modules.Handoffs.Domain;
using TokyoWS.Engine.Modules.Handoffs.Store;
using TokyoWS.Engine.Modules.Knowledge.Contract;
using TokyoWS.Engine.Modules.Knowledge.Domain;
using TokyoWS.Engine.Modules.Lessons.Contract;
using TokyoWS.Engine.Modules.Lessons.Domain;
using TokyoWS.Engine.Modules.Lessons.Store;
using TokyoWS.Engine.Modules.Notifications.Contract;
using TokyoWS.Engine.Modules.Notifications.Domain;
using TokyoWS.Engine.Modules.Notifications.Store;
using TokyoWS.Engine.Modules.Overview.Contract;
using TokyoWS.Engine.Modules.Overview.Domain;
using TokyoWS.Engine.Modules.Permissions.Contract;
using TokyoWS.Engine.Modules.Permissions.Domain;
using TokyoWS.Engine.Modules.Permissions.Store;
using TokyoWS.Engine.Modules.Pool.Contract;
using TokyoWS.Engine.Modules.Pool.Domain;
using TokyoWS.Engine.Modules.Pool.Store;
using TokyoWS.Engine.Modules.Repositories.Contract;
using TokyoWS.Engine.Modules.Repositories.Domain;
using TokyoWS.Engine.Modules.Repositories.Store;
using TokyoWS.Engine.Modules.Routing.Contract;
using TokyoWS.Engine.Modules.Routing.Domain;
using TokyoWS.Engine.Modules.Runs.Contract;
using TokyoWS.Engine.Modules.Runs.Domain;
using TokyoWS.Engine.Modules.Runs.Store;
using TokyoWS.Engine.Modules.Selection.Contract;
using TokyoWS.Engine.Modules.Selection.Domain;
using TokyoWS.Engine.Modules.Selection.Store;
using TokyoWS.Engine.Modules.Skills.Contract;
using TokyoWS.Engine.Modules.Skills.Domain;
using TokyoWS.Engine.Modules.Skills.Store;
using TokyoWS.Engine.Modules.Stages.Contract;
using TokyoWS.Engine.Modules.Stages.Domain;
using TokyoWS.Engine.Modules.Stages.Store;
using TokyoWS.Engine.Modules.StandIn.Contract;
using TokyoWS.Engine.Modules.StandIn.Domain;
using TokyoWS.Engine.Modules.StandIn.Store;
using TokyoWS.Engine.Modules.Timeline.Contract;
using TokyoWS.Engine.Modules.Timeline.Domain;
using TokyoWS.Engine.Modules.Triage.Contract;
using TokyoWS.Engine.Modules.Triage.Domain;
using TokyoWS.Engine.Modules.Usage.Contract;
using TokyoWS.Engine.Modules.Usage.Store;
using TokyoWS.Engine.Modules.Work.Contract;
using TokyoWS.Engine.Modules.Work.Domain;
using TokyoWS.Engine.Modules.Work.Store;

namespace TokyoWS.Engine.Infra;

public static class EngineRegistration
{
    public static IServiceCollection AddTokyoEngine(this IServiceCollection services, EngineOptions options)
    {
        services.AddSingleton(options);
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(_ => new Database(options.DatabasePath));

        services.AddSingleton<IEventBus, EventBus>();
        services.AddSingleton<JobSignal>();
        services.AddSingleton<IJobScheduler, JobScheduler>();
        services.AddSingleton<JobProcessor>();
        if (options.Workers > 0)
        {
            services.AddHostedService<JobWorkers>();
        }

        Schemas(services);

        services.AddSingleton<Flows>();
        services.AddSingleton<IFlows>(provider => provider.GetRequiredService<Flows>());
        services.AddSingleton<ISeed, FlowsSeed>();

        services.AddSingleton<Pool>();
        services.AddSingleton<IPool>(provider => provider.GetRequiredService<Pool>());
        services.AddSingleton<ISeed, PoolSeed>();
        services.AddSingleton<ISkills>(provider => provider.GetRequiredService<Skills>());
        services.AddSingleton<ISeed, SkillsSeed>();
        Handlers<Skills>(services, typeof(RunStarted));
        services.AddSingleton<Agents>();
        services.AddSingleton<IAgents>(provider => provider.GetRequiredService<Agents>());
        services.AddSingleton<ISeed, AgentsSeed>();
        services.AddSingleton<ISelection, ModelRouter>();
        services.AddSingleton<Connections>();
        services.AddSingleton<IConnections>(provider => provider.GetRequiredService<Connections>());
        services.AddSingleton<ISeed, ConnectionsSeed>();
        services.AddSingleton<IImpactRouter, ImpactRouter>();
        services.AddSingleton<IDoctor, EnvironmentDoctor>();
        services.AddSingleton<Work>();
        services.AddSingleton<IWork>(provider => provider.GetRequiredService<Work>());
        services.AddSingleton<IJobHandler, RefinementJobHandler>();
        services.AddSingleton<GrowthSignals>();
        services.AddSingleton<Growth>();
        services.AddSingleton<IGrowth>(provider => provider.GetRequiredService<Growth>());
        services.AddSingleton<IJobHandler, ProposalEvaluator>();

        services.AddSingleton<IRuns, Runs>();
        services.AddSingleton<IRepositoryResolver, RepositoryResolver>();
        Handlers<RunCommitter>(services, typeof(RunStateChanged));
        services.AddSingleton<IEvidence, EvidenceStore>();
        services.AddSingleton<IUsage, UsageLedger>();
        services.AddSingleton<IGates, Gates>();
        services.AddSingleton<IDecisions, Decisions>();
        services.AddSingleton<IAlerts, Alerts>();
        Handlers<Permissions>(services, typeof(RunStateChanged));
        services.AddSingleton<IPermissions>(provider => provider.GetRequiredService<Permissions>());
        services.AddSingleton<ITriage, TriagePolicy>();
        services.AddSingleton<IAssignments, AssignmentPlanner>();
        services.AddSingleton<IKnowledge, KnowledgeSearcher>();
        Handlers<Lessons>(services, typeof(DecisionMade), typeof(GateDecided), typeof(AdviceFeedbackRecorded));
        services.AddSingleton<ILessons>(provider => provider.GetRequiredService<Lessons>());
        services.AddSingleton<IKnowledgeSource, LessonsKnowledgeSource>();

        services.AddSingleton<Escalations>();
        services.AddSingleton<IEscalations>(provider => provider.GetRequiredService<Escalations>());
        services.AddSingleton<IJobHandler, GuidanceJobHandler>();

        services.AddSingleton<Handoffs>();
        services.AddSingleton<IHandoffs>(provider => provider.GetRequiredService<Handoffs>());
        services.AddSingleton<IJobHandler, AnswerJobHandler>();

        services.AddSingleton<StageStore>();
        services.AddSingleton<IStages>(provider => provider.GetRequiredService<StageStore>());
        services.AddSingleton<StageScheduler>();
        services.AddSingleton<ContextAssembler>();
        services.AddSingleton<IHandoffContext>(provider => provider.GetRequiredService<ContextAssembler>());
        services.AddSingleton<ResultApplier>();
        services.AddSingleton<IJobHandler, AttemptJobHandler>();
        Handlers<StageReactions>(services, typeof(RunStarted), typeof(GateDecided), typeof(DecisionMade), typeof(GuidanceAnswered), typeof(RunResumeRequested), typeof(ConflictUnresolved));

        services.AddSingleton<Notifications>();
        services.AddSingleton<INotifications>(provider => provider.GetRequiredService<Notifications>());
        services.AddSingleton<IJobHandler, NotifyJobHandler>();
        Handlers<Notifications>(services, typeof(AlertRaised), typeof(DecisionRequested), typeof(GateOpened));

        Handlers<StandInDesk>(services, typeof(DecisionRequested), typeof(AlertRaised));
        services.AddSingleton<IStandIn>(provider => provider.GetRequiredService<StandInDesk>());
        services.AddSingleton<IJobHandler, StandInJobHandler>();

        services.AddSingleton<IControls, Controls>();
        services.AddSingleton<ITimeline, TimelineReader>();
        services.AddSingleton<IOverview, OverviewBuilder>();
        return services;
    }

    public static async Task MigrateTokyoEngineAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        var database = services.GetRequiredService<Database>();
        await database.MigrateAsync(services.GetServices<ISchema>(), cancellationToken);

        await using var session = await database.BeginAsync(cancellationToken);
        foreach (var seed in services.GetServices<ISeed>().OrderBy(seed => seed.Order))
        {
            await seed.SeedAsync(session, cancellationToken);
        }

        await session.CommitAsync();
    }

    private static void Schemas(IServiceCollection services)
    {
        services.AddSingleton<ISchema, EventLogSchema>();
        services.AddSingleton<ISchema, RepositoriesSchema>();
        services.AddSingleton<ISchema, JobsSchema>();
        services.AddSingleton<ISchema, ReceiptsSchema>();
        services.AddSingleton<ISchema, PoolSchema>();
        services.AddSingleton<ISchema, AgentsSchema>();
        services.AddSingleton<ISchema, SkillsSchema>();
        services.AddSingleton<ISchema, SelectionSchema>();
        services.AddSingleton<ISchema, ConnectionsSchema>();
        services.AddSingleton<ISchema, WorkSchema>();
        services.AddSingleton<ISchema, GrowthSchema>();
        services.AddSingleton<ISchema, FlowsSchema>();
        services.AddSingleton<ISchema, RunsSchema>();
        services.AddSingleton<ISchema, PermissionsSchema>();
        services.AddSingleton<ISchema, EvidenceSchema>();
        services.AddSingleton<ISchema, UsageSchema>();
        services.AddSingleton<ISchema, GatesSchema>();
        services.AddSingleton<ISchema, DecisionsSchema>();
        services.AddSingleton<ISchema, AlertsSchema>();
        services.AddSingleton<ISchema, EscalationsSchema>();
        services.AddSingleton<ISchema, HandoffsSchema>();
        services.AddSingleton<ISchema, StagesSchema>();
        services.AddSingleton<ISchema, NotificationsSchema>();
        services.AddSingleton<ISchema, StandInSchema>();
        services.AddSingleton<ISchema, LessonsSchema>();
    }

    private static void Handlers<THandler>(IServiceCollection services, params Type[] eventTypes)
    where THandler : class
    {
        services.TryAddSingleton<THandler>();
        foreach (var eventType in eventTypes)
        {
            services.AddSingleton(typeof(IEventListener<>).MakeGenericType(eventType), provider => provider.GetRequiredService<THandler>());
        }
    }
}
