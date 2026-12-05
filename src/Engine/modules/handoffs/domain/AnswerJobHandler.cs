using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Modules.Crew.Contract;
using TokyoWS.Engine.Modules.Handoffs.Contract;
using TokyoWS.Engine.Modules.Runs.Contract;
using TokyoWS.Engine.Modules.Skills.Contract;
using TokyoWS.Engine.Modules.Usage.Contract;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Handoffs.Domain;

internal sealed class AnswerJobHandler(Handoffs handoffs, IAttemptRunner runner, IRuns runs, IAgents agents, ISkills skills, IUsage usage, IHandoffContext context)
    : JobHandler<QuestionRequest, QuestionAnswer>
{
    public override string Kind => Handoffs.AnswerJobKind;

    protected override async Task<QuestionRequest?> PrepareAsync(DbSession session, Job job)
    {
        var question = await Handoffs.GetQuestionAsync(session, job.RefId);
        if (question is null || question.Status != QuestionStatus.Pending)
        {
            return null;
        }

        var (sections, workspace) = await context.ForQuestionAsync(session, question.RunId);
        var agent = (await TeamAsync(session, question.RunId)).FindByRole(question.ToRole);
        return new QuestionRequest(question.RunId, question.FromLabel, question.ToRole, question.Question, sections, workspace, agent, agent is null ? null : await skills.ForRunAsync(session, question.RunId, agent.Skills));
    }

    protected override Task<QuestionAnswer> ExecuteAsync(QuestionRequest input, CancellationToken cancellationToken) =>
        runner.AnswerAsync(input, cancellationToken);

    protected override async Task CompleteAsync(DbSession session, Job job, QuestionRequest input, QuestionAnswer output)
    {
        var toLabel = input.Agent?.Label ?? input.ToRoleKey;
        await usage.RecordAsync(session, input.RunId, null, null, toLabel, output.Usage);
        await handoffs.RecordAnswerAsync(session, job.RefId, toLabel, output.Answer, output.Resolved, output.Blocker);
    }

    public override async Task AbandonAsync(DbSession session, Job job, string reason)
    {
        var question = await Handoffs.GetQuestionAsync(session, job.RefId);
        if (question is not null)
        {
            var toLabel = (await TeamAsync(session, question.RunId)).LabelFor(question.ToRole);
            await handoffs.RecordAnswerAsync(session, job.RefId, toLabel, string.Empty, resolved: false, $"The answer could not be produced: {reason}");
        }
    }

    private async Task<TeamVersion> TeamAsync(DbSession session, string runId)
    {
        var run = await runs.GetAsync(session, runId);
        return run is null ? agents.Latest : await agents.PinnedAsync(session, run.TeamVersion);
    }
}
