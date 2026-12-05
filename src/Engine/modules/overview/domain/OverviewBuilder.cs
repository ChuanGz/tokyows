using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Alerts.Contract;
using TokyoWS.Engine.Modules.Crew.Contract;
using TokyoWS.Engine.Modules.Decisions.Contract;
using TokyoWS.Engine.Modules.Flows.Contract;
using TokyoWS.Engine.Modules.Gates.Contract;
using TokyoWS.Engine.Modules.Overview.Contract;
using TokyoWS.Engine.Modules.Runs.Contract;
using TokyoWS.Engine.Modules.Stages.Contract;

namespace TokyoWS.Engine.Modules.Overview.Domain;

internal sealed class OverviewBuilder(IRuns runs, IAlerts alerts, IGates gates, IDecisions decisions, IStages stages, IFlows flows, IAgents agents, TimeProvider clock) : IOverview
{
    public async Task<OverviewSnapshot> GetAsync(DbSession session)
    {
        var all = await runs.ListAsync(session, new RunFilter(Limit: 200));
        var byId = all.ToDictionary(run => run.Id);
        var urgent = new List<UrgentItem>();

        foreach (var alert in (await alerts.OpenAsync(session)).Where(alert => byId.ContainsKey(alert.RunId)))
        {
            var run = byId[alert.RunId];
            urgent.Add(new UrgentItem(UrgentKind.Alert, alert.Kind, run.Id, run.WorkLabel, alert.Title, $"{alert.Impact} {alert.ActionNeeded}", alert.Id, run.Revision, alert.UpdatedAt));
        }

        foreach (var decision in (await decisions.PendingAsync(session)).Where(decision => byId.ContainsKey(decision.RunId)))
        {
            var run = byId[decision.RunId];
            urgent.Add(new UrgentItem(UrgentKind.Decision, null, run.Id, run.WorkLabel, decision.Question, $"{decision.RequestedBy} recommends: {Prose.Sentence(decision.Recommendation)} Waiting: {decision.WaitingWork}", decision.Id, run.Revision, decision.CreatedAt));
        }

        foreach (var gate in (await gates.OpenAsync(session)).Where(gate => byId.ContainsKey(gate.RunId)))
        {
            var run = byId[gate.RunId];
            var completion = gate.GateKey == GateKeys.CompletionConfirmation;
            urgent.Add(new UrgentItem(
                completion ? UrgentKind.Completion : UrgentKind.Approval,
                null,
                run.Id,
                run.WorkLabel,
                completion ? "Confirm completion" : $"Approve {gate.StageKey}",
                gate.Summary,
                gate.Id,
                run.Revision,
                gate.OpenedAt));
        }

        foreach (var run in all.Where(run => run.State == RunState.Blocked && urgent.All(item => item.RunId != run.Id || item.Kind != UrgentKind.Alert)))
        {
            urgent.Add(new UrgentItem(UrgentKind.Blocked, null, run.Id, run.WorkLabel, "Run is blocked", run.StateReason ?? string.Empty, null, run.Revision, run.UpdatedAt));
        }

        var active = all.Where(run => !RunStates.IsFinal(run.State)).ToList();
        var columns = flows.Active.Stages
            .Select(stage => new StageColumn(
                stage.Key,
                stage.Number,
                stage.Name,
                OwnerLabel(stage),
                active.Where(run => run.StageKey == stage.Key).Select(Card).ToList()))
            .ToList();

        var finished = all.Where(run => RunStates.IsFinal(run.State)).OrderByDescending(run => run.UpdatedAt).Take(10).Select(Card).ToList();
        var activity = (await stages.ActivityAsync(session))
            .OrderBy(agent => agent.StageNumber)
            .ThenBy(agent => agent.Area ?? string.Empty, StringComparer.OrdinalIgnoreCase)
            .ThenBy(agent => agent.AgentLabel, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return new OverviewSnapshot(
            urgent.OrderBy(item => item.Kind).ThenBy(item => item.Since).ToList(),
            columns,
            activity,
            finished,
            clock.GetUtcNow());
    }

    private string OwnerLabel(StageDefinition stage)
    {
        var roles = stage.OwnerRole is not null ? [stage.OwnerRole] : stage.Assignments.Values.Distinct().ToList();
        return string.Join(" + ", roles.Select(agents.Latest.LabelFor));
    }

    private static RunCard Card(RunRecord run) =>
        new(run.Id, run.WorkLabel, run.State, run.StageKey, run.StageNumber, run.StateReason, run.Revision, run.UpdatedAt);
}
