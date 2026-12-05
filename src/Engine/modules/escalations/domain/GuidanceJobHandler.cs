using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Modules.Crew.Contract;
using TokyoWS.Engine.Modules.Escalations.Contract;
using TokyoWS.Engine.Modules.Lessons.Contract;
using TokyoWS.Engine.Modules.Runs.Contract;
using TokyoWS.Engine.Modules.Skills.Contract;
using TokyoWS.Engine.Modules.Usage.Contract;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Escalations.Domain;

internal sealed class GuidanceJobHandler(Escalations escalations, IGuidanceAdvisor advisor, IRuns runs, IAgents agents, ISkills skills, ILessons lessons, IUsage usage)
    : JobHandler<GuidanceRequest, GuidanceReply>
{
    private const string DefaultAdvisorLabel = "Team Lead";

    private const int MaxLessons = 5;

    public override string Kind => Escalations.JobKind;

    protected override async Task<GuidanceRequest?> PrepareAsync(DbSession session, Job job)
    {
        var record = await escalations.GetAsync(session, job.RefId);
        if (record is null || record.Status != GuidanceStatus.Pending)
        {
            return null;
        }

        var teamLead = (await TeamAsync(session, record.RunId)).FindByRole(RoleKeys.TeamLead);
        return new GuidanceRequest(
            record.RunId,
            record.RequesterLabel,
            record.RequesterRole,
            record.StageNumber,
            record.StageName,
            record.Goal,
            record.Purpose,
            record.Question,
            record.RequestType,
            record.Proposal,
            record.Trace,
            record.Diagnosis,
            teamLead,
            teamLead is null ? null : await skills.ForRunAsync(session, record.RunId, teamLead.Skills),
            (await lessons.RelevantAsync(session, record.RunId, record.StageKey, MaxLessons)).Select(lesson => $"{lesson.WorkLabel}: {lesson.Situation} → {lesson.Lesson}").ToList());
    }

    protected override Task<GuidanceReply> ExecuteAsync(GuidanceRequest input, CancellationToken cancellationToken) =>
        advisor.AdviseAsync(input, cancellationToken);

    protected override async Task CompleteAsync(DbSession session, Job job, GuidanceRequest input, GuidanceReply output)
    {
        var advisorLabel = input.Advisor?.Label ?? DefaultAdvisorLabel;
        var record = await escalations.GetAsync(session, job.RefId);
        await usage.RecordAsync(session, job.RunId, record?.AttemptId, record?.StageKey, advisorLabel, output.Usage);
        var available = output.Options.Count > 0 || output.Verdict is not null;
        await escalations.CompleteAsync(session, job.RefId, output, advisorLabel, available);
    }

    public override async Task AbandonAsync(DbSession session, Job job, string reason)
    {
        var advisorLabel = (await TeamAsync(session, job.RunId)).FindByRole(RoleKeys.TeamLead)?.Label ?? DefaultAdvisorLabel;
        await escalations.CompleteAsync(session, job.RefId, new GuidanceReply(RequestType.Ideas, [], null, "Raise the blocker to the operator.", reason, null, []), advisorLabel, available: false);
    }

    private async Task<TeamVersion> TeamAsync(DbSession session, string runId)
    {
        var run = await runs.GetAsync(session, runId);
        return run is null ? agents.Latest : await agents.PinnedAsync(session, run.TeamVersion);
    }
}
