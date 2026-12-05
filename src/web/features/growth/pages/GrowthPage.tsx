import { useState } from "react";
import { engine } from "../../../engine-client/client";
import type { AgentProfile, FlowDefinition, GrowthSignal, GrowthTarget, Proposal, ProposalChange, SkillEntry } from "../../../engine-client/types";
import type { Polled } from "../../../engine-client/usePolling";
import { usePolling } from "../../../engine-client/usePolling";
import { Button, Details, Empty, Notice, Section, Tag } from "../../../ui/controls";
import type { Tone } from "../../../ui/controls";
import { compact, humanize, timeAgo } from "../../../ui/format";
import { actionLabels, adoptionLabel, nextActions, scoreRows, signalEvidence, statusTone, type ProposalAction } from "../state/proposalDraft";

type Draft = { kind: GrowthTarget; id: string; evidence: string; signalKey: string | null };
type Evaluation = NonNullable<Proposal["evaluation"]>;
type EvaluationResult = NonNullable<Evaluation["result"]>;

function outcomeTone(outcome: { succeeded: boolean; error: string | null }): "good" | "warning" | "critical" {
  if (outcome.succeeded) return "good";
  return outcome.error === "Conflict" ? "warning" : "critical";
}

function actionVariant(action: ProposalAction): "primary" | "danger" | "secondary" {
  if (action === "activate" || action === "approve") return "primary";
  return action === "reject" || action === "rollback" ? "danger" : "secondary";
}

const verdictTones: Record<EvaluationResult["verdict"], Tone> = { better: "good", same: "neutral", worse: "critical" };

export function GrowthPage() {
  const signals = usePolling(engine.growthSignals, "", 60000);
  const proposals = usePolling(engine.proposals, "", 5000);
  const [drafting, setDrafting] = useState<Draft>();
  const [notice, setNotice] = useState<{ tone: "good" | "warning" | "critical"; text: string }>();

  const onAction = async (proposal: Proposal, action: ProposalAction) => {
    const outcome = await engine.proposalAction(proposal.id, action, proposal.revision);
    setNotice({ tone: outcomeTone(outcome), text: [outcome.message, ...outcome.problems].join(" ") });
    proposals.refresh();
  };

  const draftFrom = (signal: GrowthSignal) => { setDrafting({ kind: signal.suggestedTargetKind, id: signal.suggestedTargetId, evidence: signalEvidence(signal), signalKey: signal.key }); };

  return (
    <>
      <header className="page-header">
        <div>
          <h1>Growth</h1>
          <p>Improve one Agent, skill, or flow at a time: evidence, a before/after evaluation, your approval, a new version, and a one-step rollback.</p>
        </div>
        <div className="row">
          <Button onClick={() => { setDrafting({ kind: "skill", id: "", evidence: "", signalKey: null }); }}>New proposal</Button>
        </div>
      </header>
      {notice && <Notice tone={notice.tone}>{notice.text}</Notice>}

      <SignalsSection signals={signals} onDraft={draftFrom} />

      {drafting && (
        <ProposalForm
          initial={drafting}
          onClose={() => { setDrafting(undefined); }}
          onCreated={(message) => {
            setDrafting(undefined);
            setNotice({ tone: "good", text: message });
            proposals.refresh();
          }}
        />
      )}

      <Section title="Proposals">
        {proposals.error && <Notice tone="critical">{proposals.error}</Notice>}
        {proposals.data?.length === 0 && <Empty>No proposals yet.</Empty>}
        <div className="stack">
          {proposals.data?.map((proposal) => (
            <ProposalCard key={proposal.id} proposal={proposal} onAction={(action) => { void onAction(proposal, action); }} />
          ))}
        </div>
      </Section>
    </>
  );
}

function SignalsSection({ signals, onDraft }: { signals: Polled<GrowthSignal[]>; onDraft: (signal: GrowthSignal) => void }) {
  return (
    <Section title="Signals from recent runs">
      {signals.error && <Notice tone="critical">{signals.error}</Notice>}
      {signals.data?.length === 0 && <Empty>No recurring failure, upstream rework, or Team Lead correction yet.</Empty>}
      <div className="stack">
        {signals.data?.map((signal) => (
          <article className="card spread" key={signal.key}>
            <div>
              <Tag tone="warning">{humanize(signal.kind)}</Tag> <span className="strong">{signal.subject}</span>
              <ul className="small muted">
                {signal.examples.map((example) => (
                  <li key={example}>{example}</li>
                ))}
              </ul>
            </div>
            <Button onClick={() => { onDraft(signal); }}>Draft a fix</Button>
          </article>
        ))}
      </div>
    </Section>
  );
}

function ProposalCard({ proposal, onAction }: { proposal: Proposal; onAction: (action: ProposalAction) => void }) {
  const adoption = adoptionLabel(proposal);
  const evaluation = proposal.evaluation;
  return (
    <article className="card stack">
      <div className="spread">
        <div>
          <Tag tone={statusTone(proposal.status)}>{humanize(proposal.status)}</Tag> <span className="strong">{proposal.title}</span>{" "}
          <span className="muted small">
            {proposal.targetKind} {proposal.targetId} · from version {proposal.baseVersion}
            {proposal.activatedVersion !== null && ` → ${String(proposal.activatedVersion)}`} · {timeAgo(proposal.createdAt)}
          </span>
        </div>
        <div className="row">
          {nextActions(proposal.status).map((action) => (
            <Button key={action} variant={actionVariant(action)} onClick={() => { onAction(action); }}>
              {actionLabels[action]}
            </Button>
          ))}
        </div>
      </div>
      <p className="small" style={{ whiteSpace: "pre-wrap" }}>
        {proposal.evidence}
      </p>
      {proposal.status === "Evaluating" && <p className="muted small">The Team Lead is comparing the versions…</p>}
      {evaluation?.error && <Notice tone="critical">{evaluation.error}</Notice>}
      {evaluation?.result && <EvaluationView proposal={proposal} evaluation={evaluation} result={evaluation.result} />}
      <ApprovedBy proposal={proposal} />
      {adoption && <Tag tone={adoption.tone}>{adoption.text}</Tag>}
      <Details summary="The proposed change">
        <pre className="small" style={{ whiteSpace: "pre-wrap" }}>
          {proposal.change.instructions ?? JSON.stringify(proposal.change.agent ?? proposal.change.flow, null, 2)}
        </pre>
      </Details>
    </article>
  );
}

function ApprovedBy({ proposal }: { proposal: Proposal }) {
  if (!proposal.approvedBy) return null;
  return (
    <p className="muted small">
      Approved by {proposal.approvedBy}
      {proposal.approvedAt && ` ${timeAgo(proposal.approvedAt)}`}.
    </p>
  );
}

function EvaluationView({ proposal, evaluation, result }: { proposal: Proposal; evaluation: Evaluation; result: EvaluationResult }) {
  const rows = scoreRows(proposal);
  return (
    <div className="stack">
      <div>
        <Tag tone={verdictTones[result.verdict]}>{result.verdict}</Tag>{" "}
        <span className="small">{result.rationale}</span>{" "}
        <span className="muted small">
          ({compact(evaluation.inputTokens)} in / {compact(evaluation.outputTokens)} out tokens)
        </span>
      </div>
      <table className="table">
        <thead>
          <tr>
            <th>Rubric</th>
            <th className="num">Before</th>
            <th className="num">After</th>
            <th className="num">Change</th>
          </tr>
        </thead>
        <tbody>
          {rows.map((row) => (
            <tr key={row.item}>
              <td>{row.item}</td>
              <td className="num">{row.before}</td>
              <td className="num">{row.after}</td>
              <td className="num strong">{row.delta}</td>
            </tr>
          ))}
        </tbody>
      </table>
      {result.risks.length > 0 && <p className="muted small">Risks: {result.risks.join("; ")}</p>}
    </div>
  );
}

function proposalChange(kind: GrowthTarget, skillText: string, agentDraft: AgentProfile | undefined, flowValue: FlowDefinition | undefined): ProposalChange {
  if (kind === "skill") return { instructions: skillText };
  if (kind === "agent") return { agent: agentDraft ?? null };
  return { flow: flowValue ?? null };
}

function ProposalForm({
  initial,
  onClose,
  onCreated,
}: {
  initial: Draft;
  onClose: () => void;
  onCreated: (message: string) => void;
}) {
  const { skills, agents, activeFlow } = useTargets();
  const [kind, setKind] = useState<GrowthTarget>(initial.kind);
  const [targetId, setTargetId] = useState(initial.id);
  const [title, setTitle] = useState("");
  const [evidence, setEvidence] = useState(initial.evidence);
  const [instructions, setInstructions] = useState<string>();
  const [agent, setAgent] = useState<AgentProfile>();
  const [flowDraft, setFlowDraft] = useState<FlowDefinition>();
  const [problems, setProblems] = useState<string[]>([]);
  const [saving, setSaving] = useState(false);

  const flowKey = activeFlow?.key ?? "";
  const effectiveTarget = kind === "flow" ? flowKey : targetId;
  const skillText = instructions ?? skillInstructions(skills, targetId);
  const agentDraft = agentFor(agent, agents, targetId);
  const flowValue = flowDraft ?? activeFlow;
  const ready = !saving && filled(title, evidence, effectiveTarget);

  const onCreate = async () => {
    setSaving(true);
    const outcome = await engine.createProposal(kind, effectiveTarget, title, evidence, proposalChange(kind, skillText, agentDraft, flowValue), initial.signalKey);
    setSaving(false);
    if (outcome.succeeded) onCreated(outcome.message);
    else setProblems([outcome.message, ...outcome.problems]);
  };

  return (
    <Section title="New proposal" aside={<Button onClick={onClose}>Cancel</Button>}>
      <div className="card stack">
        <p className="muted small">One small change to one target. It is evaluated before/after, needs your approval, and becomes a new version you can roll back.</p>
        <ProblemList problems={problems} />
        <div className="row">
          <label className="field">
            Target
            <select
              value={kind}
              onChange={(event) => {
                setKind(event.target.value as GrowthTarget);
                setTargetId("");
              }}
            >
              <option value="skill">Skill</option>
              <option value="agent">Agent</option>
              <option value="flow">Flow limits</option>
            </select>
          </label>
          <TargetPicker
            kind={kind}
            targetId={targetId}
            skills={skills}
            agents={agents}
            flowKey={flowKey}
            onSkill={(id) => { setTargetId(id); setInstructions(undefined); }}
            onAgent={(id) => { setTargetId(id); setAgent(undefined); }}
          />
          <label className="field" style={{ flex: 1 }}>
            Title
            <input className="input" value={title} onChange={(event) => { setTitle(event.target.value); }} placeholder="What the change does, in a few words" />
          </label>
        </div>
        <label className="field">
          Evidence (what went wrong, and where)
          <textarea rows={4} value={evidence} onChange={(event) => { setEvidence(event.target.value); }} />
        </label>
        <ChangeEditor
          kind={kind}
          targetId={targetId}
          skillText={skillText}
          agent={agentDraft}
          flow={flowValue}
          onInstructions={setInstructions}
          onAgent={setAgent}
          onFlow={setFlowDraft}
        />
        <div className="row">
          <Button variant="primary" onClick={() => { void onCreate(); }} disabled={!ready}>
            {saving ? "Drafting…" : "Draft proposal"}
          </Button>
        </div>
      </div>
    </Section>
  );
}

function agentFor(edited: AgentProfile | undefined, agents: AgentProfile[], targetId: string): AgentProfile | undefined {
  return edited?.id === targetId ? edited : agents.find((candidate) => candidate.id === targetId);
}

function filled(...values: string[]): boolean {
  return values.every((value) => value.trim() !== "");
}

function useTargets() {
  const skills = usePolling(engine.skills, "", 60000);
  const team = usePolling(engine.team, "", 60000);
  const flow = usePolling(engine.flow, "", 60000);
  return { skills: skills.data, agents: team.data?.current.agents ?? [], activeFlow: flow.data?.active };
}

function skillInstructions(skills: SkillEntry[] | undefined, skillId: string): string {
  return skills?.find((entry) => entry.skill.skillId === skillId)?.skill.instructions ?? "";
}

function ChangeEditor({ kind, targetId, skillText, agent, flow, onInstructions, onAgent, onFlow }: {
  kind: GrowthTarget;
  targetId: string;
  skillText: string;
  agent: AgentProfile | undefined;
  flow: FlowDefinition | undefined;
  onInstructions: (text: string) => void;
  onAgent: (agent: AgentProfile) => void;
  onFlow: (flow: FlowDefinition) => void;
}) {
  if (kind === "skill" && targetId) {
    return (
      <label className="field">
        New instructions
        <textarea rows={10} style={{ fontFamily: "monospace" }} value={skillText} onChange={(event) => { onInstructions(event.target.value); }} />
      </label>
    );
  }
  if (kind === "agent" && agent) return <AgentEditor agent={agent} onChange={onAgent} />;
  if (kind === "flow" && flow) return <FlowLimitsEditor flow={flow} onChange={onFlow} />;
  return null;
}

function ProblemList({ problems }: { problems: string[] }) {
  if (problems.length === 0) return null;
  return (
    <Notice tone="critical">
      <ul>
        {problems.map((problem) => (
          <li key={problem}>{problem}</li>
        ))}
      </ul>
    </Notice>
  );
}

function TargetPicker({ kind, targetId, skills, agents, flowKey, onSkill, onAgent }: {
  kind: GrowthTarget;
  targetId: string;
  skills: SkillEntry[] | undefined;
  agents: AgentProfile[];
  flowKey: string;
  onSkill: (id: string) => void;
  onAgent: (id: string) => void;
}) {
  if (kind === "flow") return <span className="small muted">Active flow: {flowKey}</span>;
  if (kind === "skill") {
    return (
      <label className="field">
        Skill
        <select value={targetId} onChange={(event) => { onSkill(event.target.value); }}>
          <option value="">Choose…</option>
          {skills?.map((entry) => (
            <option key={entry.skill.skillId} value={entry.skill.skillId}>
              {entry.skill.skillId} (v{entry.skill.version})
            </option>
          ))}
        </select>
      </label>
    );
  }
  return (
    <label className="field">
      Agent
      <select value={targetId} onChange={(event) => { onAgent(event.target.value); }}>
        <option value="">Choose…</option>
        {agents.map((candidate) => (
          <option key={candidate.id} value={candidate.id}>
            {candidate.name ? `${candidate.name} · ${candidate.roleTitle}` : candidate.roleTitle}
          </option>
        ))}
      </select>
    </label>
  );
}

function AgentEditor({ agent, onChange }: { agent: AgentProfile; onChange: (agent: AgentProfile) => void }) {
  return (
    <div className="stack">
      {(["traits", "style", "model", "effort"] as const).map((field) => (
        <label className="field" key={field}>
          {humanize(field)}
          {field === "traits" || field === "style" ? (
            <textarea rows={2} value={agent[field]} onChange={(event) => { onChange({ ...agent, [field]: event.target.value }); }} />
          ) : (
            <input className="input" value={agent[field]} onChange={(event) => { onChange({ ...agent, [field]: event.target.value }); }} />
          )}
        </label>
      ))}
    </div>
  );
}

function FlowLimitsEditor({ flow, onChange }: { flow: FlowDefinition; onChange: (flow: FlowDefinition) => void }) {
  return (
    <div className="row">
      {(Object.keys(flow.limits) as (keyof FlowDefinition["limits"])[]).map((field) => (
        <label className="field" key={field}>
          {humanize(field)}
          <input
            className="input"
            type="number"
            min={0}
            value={flow.limits[field]}
            onChange={(event) => { onChange({ ...flow, limits: { ...flow.limits, [field]: Number(event.target.value) } }); }}
          />
        </label>
      ))}
    </div>
  );
}
