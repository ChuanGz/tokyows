using System.Text;
using TokyoWS.Connectors.Contract;
using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Connections.Contract;
using TokyoWS.Engine.Modules.Crew.Contract;
using TokyoWS.Engine.Modules.Decisions.Contract;
using TokyoWS.Engine.Modules.Escalations.Contract;
using TokyoWS.Engine.Modules.Evidence.Contract;
using TokyoWS.Engine.Modules.Flows.Contract;
using TokyoWS.Engine.Modules.Handoffs.Contract;
using TokyoWS.Engine.Modules.Lessons.Contract;
using TokyoWS.Engine.Modules.Routing.Contract;
using TokyoWS.Engine.Modules.Runs.Contract;
using TokyoWS.Engine.Modules.Skills.Contract;
using TokyoWS.Engine.Modules.Stages.Contract;
using TokyoWS.Engine.Modules.Stages.Store;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Stages.Domain;

internal sealed class ContextAssembler(IHandoffs handoffs, IDecisions decisions, IEscalations escalations, ILessons lessons, IEvidence evidence, IFlows flows, IRuns runs, IAgents agents, ISkills skills, IConnections connections, IImpactRouter router, IWorkspace workspace, IConnectionProbe probe) : IHandoffContext
{
    public const string UnfinishedChangesKind = "unfinished-changes";

    private const int MaxOutputLength = 16_000;

    private const int MaxLessons = 5;

    private async Task<ContextSection?> UnfinishedChangesAsync(DbSession session, string runId, AttemptRecord latest)
    {
        if (latest.State != AttemptState.Errored)
        {
            return null;
        }

        var left = (await evidence.ListAsync(session, runId)).LastOrDefault(item => item.AttemptId == latest.Id && item.Kind == UnfinishedChangesKind);
        return left is null
            ? null
            : new ContextSection(
                "Unfinished changes from the interrupted attempt",
                $"The previous attempt stopped before it reported ({ContextCompactor.TrimLogOutput(latest.Result!.Summary)}). Its edits are still in the working copy. Keep what fits the goal and finish it; revert what does not. {left.Title}.\n\n{left.Content}");
    }

    public async Task<AttemptRequest> BuildAsync(DbSession session, RunRecord run, StageDefinition stage, AttemptRecord attempt)
    {
        var flow = flows.ForVersion(run.FlowVersion);
        var sections = new List<ContextSection> { WorkItemSection(run.WorkItem) };

        foreach (var earlier in flow.Stages.Where(candidate => flow.IsBefore(candidate.Key, stage.Key)))
        {
            var isAdjacent = earlier.Number == stage.Number - 1;
            var maxLength = isAdjacent ? MaxOutputLength : ContextCompactor.DefaultMaxCompactOutputLength;
            foreach (var output in await StageStore.LatestCompletedOutputAsync(session, run.Id, earlier.Key))
            {
                sections.Add(OutputSection(earlier, output, maxLength));
            }
        }

        var handoff = await handoffs.LatestIntoAsync(session, run.Id, stage.Key);
        if (handoff is not null)
        {
            sections.Add(new ContextSection(
                $"Handoff from {handoff.SenderLabel}",
                $"Goal: {handoff.Goal}\nContext: {handoff.Context}\nExpected output: {handoff.ExpectedOutput}{List("Open questions", handoff.OpenQuestions)}"));
        }

        var decided = (await decisions.ForRunAsync(session, run.Id)).Where(decision => decision.Status == DecisionStatus.Decided).ToList();
        if (decided.Count > 0)
        {
            sections.Add(new ContextSection(
                "Decisions made by the operator (binding)",
                string.Join("\n", decided.Select(decision => $"- {decision.Question} → {decision.Choice}{(decision.Note is null ? string.Empty : $" ({decision.Note})")}"))));
        }

        var learned = await lessons.RelevantAsync(session, run.Id, stage.Key, MaxLessons);
        if (learned.Count > 0)
        {
            sections.Add(new ContextSection(
                "Lessons the team recorded in earlier runs",
                string.Join("\n", learned.Select(lesson => $"- {lesson.WorkLabel}, {lesson.Kind.Replace('-', ' ')}: {lesson.Situation} → {lesson.Lesson} ({Prose.Sentence(lesson.Reason)})"))));
        }

        var guidance = await escalations.LatestAnsweredAsync(session, attempt.GoalKey);
        if (guidance?.Reply is { } reply)
        {
            sections.Add(new ContextSection($"Guidance from {guidance.AdvisorLabel}", GuidanceText(reply)));
        }

        var earlierAttempts = (await StageStore.ForGoalAsync(session, attempt.GoalKey))
            .Where(previous => previous.Id != attempt.Id && previous.State is AttemptState.Failed or AttemptState.Errored && previous.Result is not null)
            .ToList();
        if (earlierAttempts.Count > 0)
        {
            sections.Add(new ContextSection("Your earlier attempts at this goal", string.Join("\n\n", earlierAttempts.Select(AttemptText))));
            if (await UnfinishedChangesAsync(session, run.Id, earlierAttempts.MaxBy(previous => previous.FinishedAt)!) is { } unfinished)
            {
                sections.Add(unfinished);
            }
        }

        var findings = (await evidence.FindingsAsync(session, run.Id)).Where(finding => finding.Disposition == $"rework:{stage.Key}").TakeLast(10).ToList();
        if (findings.Count > 0)
        {
            sections.Add(new ContextSection(
                "Findings that sent work back to this stage",
                string.Join("\n", findings.Select(finding => $"- [{finding.Severity}] {finding.Text}{(finding.Criterion is null ? string.Empty : $" (criterion: {finding.Criterion})")}"))));
        }

        var answers = (await handoffs.QuestionsAsync(session, run.Id)).Where(question => question.StageKey == stage.Key && question.Status != QuestionStatus.Pending).ToList();
        if (answers.Count > 0)
        {
            sections.Add(new ContextSection(
                "Answers from teammates",
                string.Join("\n", answers.Select(question => question.Status == QuestionStatus.Answered
                    ? $"- {question.FromLabel} asked: {question.Question}\n  {question.ToLabel}: {question.Answer}"
                    : $"- {question.FromLabel} asked: {question.Question}\n  Unresolved ({question.ToLabel}): {Prose.Sentence(question.Blocker)} the operator has been alerted; state your assumption."))));
        }

        if (attempt.Area is not null)
        {
            var others = stage.Assignments.Where(pair => pair.Key != attempt.Area).Select(pair => pair.Key).ToList();
            sections.Add(new ContextSection(
                "Your assignment",
                $"You own the {attempt.Area} part of this stage.{(others.Count == 0 ? string.Empty : $" Other parts ({string.Join(", ", others)}) belong to teammates; follow the shared interface reference and ask them about anything it does not settle.")}"));
        }

        if (attempt.Note is not null)
        {
            sections.Add(new ContextSection("Why this attempt", attempt.Note));
        }

        if (stage.NeedsWorkspace && WorkingCopySection(run) is { } workingCopy)
        {
            sections.Add(workingCopy);
        }

        if (await DomainSectionAsync(session, run, flow, stage, sections) is { } domainSection)
        {
            sections.Add(domainSection);
        }

        var criteria = await CriteriaAsync(session, run.Id);
        var agent = (await agents.PinnedAsync(session, run.TeamVersion)).FindByRole(attempt.RoleKey);
        return new AttemptRequest(
            run.Id,
            attempt.Id,
            stage.Number,
            stage.Key,
            stage.Name,
            attempt.RoleKey,
            stage.OutputKind,
            stage.Goal,
            stage.Purpose,
            stage.ExpectedOutput,
            criteria,
            sections,
            stage.NeedsWorkspace ? run.WorkspacePath : null,
            attempt.Area,
            agent,
            agent is null ? null : CoreSkills.Apply(attempt.RoleKey, await skills.ForRunAsync(session, run.Id, agent.Skills)));
    }

    public async Task<(IReadOnlyList<ContextSection> Sections, string? WorkspacePath)> ForQuestionAsync(DbSession session, string runId)
    {
        var sections = new List<ContextSection>();
        var run = await runs.GetAsync(session, runId);
        var flow = run is null ? flows.Active : flows.ForVersion(run.FlowVersion);
        if (run is not null)
        {
            sections.Add(WorkItemSection(run.WorkItem));
        }

        foreach (var stage in flow.Stages.Where(stage => stage.OutputKind is OutputKind.Analysis or OutputKind.Design))
        {
            foreach (var output in await StageStore.LatestCompletedOutputAsync(session, runId, stage.Key))
            {
                sections.Add(OutputSection(stage, output));
            }
        }

        return (sections, run?.WorkspacePath);
    }

    public async Task<IReadOnlyList<string>> CriteriaAsync(DbSession session, string runId)
    {
        var run = await runs.GetAsync(session, runId);
        var analysis = (run is null ? flows.Active : flows.ForVersion(run.FlowVersion)).Stages.FirstOrDefault(stage => stage.OutputKind == OutputKind.Analysis);
        if (analysis is null)
        {
            return [];
        }

        var outputs = await StageStore.LatestCompletedOutputAsync(session, runId, analysis.Key);
        return outputs.SelectMany(output => output.Result!.Criteria).Distinct().ToList();
    }

    private ContextSection? WorkingCopySection(RunRecord run)
    {
        var repository = probe.Describe().FirstOrDefault(connection => connection.Kind == ConnectionKind.Repository && string.Equals(connection.Name, run.RepositoryKey, StringComparison.OrdinalIgnoreCase));
        return repository is null || repository.Members.Count == 0
            ? null
            : new ContextSection(
                "Repositories in your working copy",
                $"The working copy holds {repository.Members.Count} repositories, each in its own folder: {string.Join(", ", repository.Members)}. Keep each change in the repository it belongs to, and keep their shared contracts consistent.");
    }

    private async Task<ContextSection?> DomainSectionAsync(DbSession session, RunRecord run, FlowDefinition flow, StageDefinition stage, IReadOnlyList<ContextSection> sections)
    {
        var rules = await connections.CurrentAsync(session);
        if (rules.Domains.Count == 0)
        {
            return null;
        }

        var paths = sections.SelectMany(section => router.Citations(section.Body)).ToList();
        foreach (var earlier in flow.Stages.Where(candidate => flow.IsBefore(candidate.Key, stage.Key)))
        {
            foreach (var output in await StageStore.LatestCompletedOutputAsync(session, run.Id, earlier.Key))
            {
                paths.AddRange(output.Result!.AffectedAreas);
            }
        }

        var implemented = flow.Stages.Any(candidate => candidate.OutputKind == OutputKind.Implementation && flow.IsBefore(candidate.Key, stage.Key));
        if (implemented && run.WorkspacePath is not null)
        {
            var diff = await workspace.GetChangesAsync(new WorkspaceLease(run.Id, run.RepositoryKey, run.WorkspacePath, run.WorkspaceBase ?? string.Empty), CancellationToken.None);
            if (diff.IsSuccess)
            {
                paths.AddRange(router.PathsInDiff(diff.Value!));
            }
        }

        var route = router.Route(rules.Domains, run.RepositoryKey, paths);
        if (route.Domains.Count == 0)
        {
            return null;
        }

        var text = new StringBuilder();
        foreach (var domain in route.Domains)
        {
            text.Append("- ").Append(domain.Name).Append(" (").Append(domain.Reason).Append(')');
            if (domain.Repositories.Count > 1 || !domain.Repositories.Contains(run.RepositoryKey, StringComparer.OrdinalIgnoreCase))
            {
                text.Append(" — repositories: ").Append(string.Join(", ", domain.Repositories));
            }

            text.AppendLine();
            foreach (var item in domain.Checklist)
            {
                text.Append("  - [ ] ").AppendLine(item);
            }
        }

        return new ContextSection(
            "Domain rules that apply (account for every item; say which ones do not apply and why)",
            text.ToString().TrimEnd());
    }

    private static ContextSection WorkItemSection(WorkItem item)
    {
        var text = new StringBuilder();
        text.Append(item.Reference.Key).Append(": ").AppendLine(item.Title);
        if (item.Url is not null)
        {
            text.AppendLine(item.Url);
        }

        text.AppendLine().AppendLine(item.Description);
        foreach (var (name, value) in item.Fields)
        {
            text.Append("- ").Append(name).Append(": ").AppendLine(value);
        }

        foreach (var comment in item.Comments.TakeLast(10))
        {
            text.Append("Comment by ").Append(comment.Author).Append(": ").AppendLine(comment.Body);
        }

        return new ContextSection("Work item", text.ToString().Trim());
    }

    private static ContextSection OutputSection(StageDefinition stage, AttemptRecord output, int maxLength = MaxOutputLength)
    {
        var result = output.Result!;
        var text = new StringBuilder(ContextCompactor.Clip(result.Output, maxLength));
        if (result.Criteria.Count > 0)
        {
            text.Append(List("Acceptance criteria", result.Criteria));
        }

        if (result.AffectedAreas.Count > 0)
        {
            text.Append("\nAffected areas: ").Append(string.Join(", ", result.AffectedAreas));
        }

        if (result.PlannedFiles.Count > 0)
        {
            text.Append("\nPlanned files: ").Append(string.Join(", ", result.PlannedFiles));
        }

        if (!string.IsNullOrWhiteSpace(result.InterfaceReference))
        {
            text.Append("\n\nShared interface reference:\n").Append(ContextCompactor.Clip(result.InterfaceReference, maxLength));
        }

        var area = output.Area is null ? string.Empty : $" ({output.Area})";
        return new ContextSection($"{stage.Label}{area} output from {output.AgentLabel}", text.ToString());
    }

    private static string GuidanceText(GuidanceReply reply)
    {
        var text = new StringBuilder();
        if (reply.Verdict is { } verdict)
        {
            text.Append("Verdict on your proposal: ").AppendLine(verdict.ToString());
        }

        foreach (var option in reply.Options.OrderBy(option => option.Rank))
        {
            text.Append(option.Rank).Append(". ").Append(option.Option).Append(" — ").AppendLine(option.Rationale);
        }

        text.Append("Recommended next step: ").AppendLine(reply.RecommendedNextStep);
        text.Append("Rationale: ").Append(reply.Rationale);
        if (reply.UnderstandingCheck is not null)
        {
            text.Append("\nOn your diagnosis: ").Append(reply.UnderstandingCheck);
        }

        return text.ToString();
    }

    private static string AttemptText(AttemptRecord attempt)
    {
        var result = attempt.Result!;
        var text = new StringBuilder($"{attempt.State} at {attempt.FinishedAt:u}: {ContextCompactor.TrimLogOutput(result.Summary)}");
        foreach (var step in result.Trace)
        {
            text.Append("\n- ").Append(step.Step).Append(" using ").Append(step.Approach);
            if (step.Blocker is not null)
            {
                text.Append("; blocked by ").Append(step.Blocker);
            }
        }

        if (result.Diagnosis is { Known: true } diagnosis)
        {
            text.Append("\nDiagnosis: ").Append(diagnosis.Cause);
        }

        return text.ToString();
    }

    private static string List(string title, IReadOnlyList<string> items) =>
        items.Count == 0 ? string.Empty : $"\n{title}:\n{string.Join("\n", items.Select(item => $"- {item}"))}";
}
