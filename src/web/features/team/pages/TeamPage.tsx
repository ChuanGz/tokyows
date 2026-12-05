import { useState } from "react";
import { engine } from "../../../engine-client/client";
import type { AgentProfile, PoolView, TeamResponse, TeamVersion, VersionResult } from "../../../engine-client/types";
import { usePolling } from "../../../engine-client/usePolling";
import { Button, Notice, Section, Tag } from "../../../ui/controls";
import type { Tone } from "../../../ui/controls";
import { timeAgo } from "../../../ui/format";
import { AgentCard } from "../components/AgentCard";
import { changedAgents, teamProblems } from "../state/teamDraft";

function resultTone(result: VersionResult<TeamVersion>): Tone {
  if (result.succeeded) return "good";
  return result.error === "Conflict" ? "warning" : "critical";
}

function changesOf(saved: TeamVersion | undefined, draft: AgentProfile[] | undefined): string[] {
  return draft && saved ? changedAgents(saved.agents, draft) : [];
}

export function TeamPage() {
  const team = usePolling(engine.team, "", 60000);
  const pool = usePolling(engine.pool, "", 60000);
  const skills = usePolling(engine.skills, "", 60000);
  const [draft, setDraft] = useState<AgentProfile[]>();
  const [seenVersion, setSeenVersion] = useState<number>();

  const saved = team.data?.current;
  const changed = changesOf(saved, draft);

  if (saved && saved.version !== seenVersion) {
    setSeenVersion(saved.version);
    if (changed.length === 0) setDraft(saved.agents);
  }

  if (team.error) return <Notice tone="critical">{team.error}</Notice>;
  if (!team.data || !saved || !draft) return <p className="muted">Loading…</p>;

  return <TeamEditor view={team.data} pool={pool.data} library={skills.data?.map((entry) => entry.skill.skillId)} draft={draft} changed={changed} onDraft={setDraft} onSaved={team.refresh} />;
}

interface TeamEditorProps {
  view: TeamResponse;
  pool: PoolView | undefined;
  library: string[] | undefined;
  draft: AgentProfile[];
  changed: string[];
  onDraft: (draft: AgentProfile[]) => void;
  onSaved: () => void;
}

function TeamEditor({ view, pool, library, draft, changed, onDraft, onSaved }: TeamEditorProps) {
  const [notes, setNotes] = useState("");
  const [result, setResult] = useState<VersionResult<TeamVersion>>();
  const [saving, setSaving] = useState(false);
  const saved = view.current;
  const dirty = changed.length > 0;
  const providers = pool?.current.catalog.providers ?? [];
  const problems = pool ? teamProblems(draft, providers, library) : [];
  const update = (id: string, change: (agent: AgentProfile) => AgentProfile) => { onDraft(draft.map((agent) => (agent.id === id ? change(agent) : agent))); };

  const onSave = async () => {
    setSaving(true);
    const outcome = await engine.saveTeam(saved.version, draft, notes);
    setResult(outcome);
    setSaving(false);
    if (outcome.succeeded) {
      setNotes("");
      onSaved();
    }
  };

  return (
    <>
      <header className="page-header">
        <div>
          <h1>Team</h1>
          <p>
            Version {saved.version}, saved by {saved.actor} {timeAgo(saved.createdAt)}. New runs use the latest version; active runs keep theirs.
          </p>
        </div>
        <div className="row">
          {dirty && <Tag tone="info">{changed.length} changed</Tag>}
          <input className="input" placeholder="What changed and why" aria-label="Version notes" value={notes} onChange={(event) => { setNotes(event.target.value); }} />
          <Button onClick={() => { onDraft(saved.agents); }} disabled={!dirty}>
            Discard
          </Button>
          <Button variant="primary" onClick={() => { void onSave(); }} disabled={!dirty || problems.length > 0 || saving}>
            {saving ? "Saving…" : "Save new version"}
          </Button>
        </div>
      </header>

      {result && <ResultNotice result={result} />}
      {problems.map((problem) => (
        <Notice key={problem} tone="warning">
          {problem}
        </Notice>
      ))}
      {!dirty &&
        view.problems.map((problem) => (
          <Notice key={`${problem.subject}-${problem.message}`} tone="warning">
            {problem.subject}: {problem.message}
          </Notice>
        ))}

      <Section title="Agents">
        <div className="stack">
          {draft.map((agent) => (
            <AgentCard key={agent.id} agent={agent} providers={providers} library={library} edited={changed.includes(agent.id)} onChange={(change) => { update(agent.id, change); }} />
          ))}
        </div>
      </Section>

      <VersionsSection view={view} />
    </>
  );
}

function ResultNotice({ result }: { result: VersionResult<TeamVersion> }) {
  return (
    <Notice tone={resultTone(result)}>
      {result.message}
      {result.problems.length > 0 && (
        <ul>
          {result.problems.map((problem) => (
            <li key={problem}>{problem}</li>
          ))}
        </ul>
      )}
    </Notice>
  );
}

function VersionsSection({ view }: { view: TeamResponse }) {
  return (
    <Section title="Versions">
      <table className="table card" style={{ padding: 0 }}>
        <thead>
          <tr>
            <th>Version</th>
            <th>Saved</th>
            <th>By</th>
            <th>Notes</th>
          </tr>
        </thead>
        <tbody>
          {view.history.map((version) => (
            <tr key={version.version}>
              <td className="strong">{version.version}</td>
              <td>{timeAgo(version.createdAt)}</td>
              <td>{version.actor}</td>
              <td className="muted">{version.notes ?? "—"}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </Section>
  );
}
