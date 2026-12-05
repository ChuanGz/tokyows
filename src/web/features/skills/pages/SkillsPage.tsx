import { useEffect, useState } from "react";
import { engine } from "../../../engine-client/client";
import type { SkillEntry, SkillVersion, VersionResult } from "../../../engine-client/types";
import { usePolling } from "../../../engine-client/usePolling";
import { Button, Empty, Notice, Section, Tag } from "../../../ui/controls";
import type { Tone } from "../../../ui/controls";
import { timeAgo } from "../../../ui/format";

function resultTone(result: VersionResult<SkillVersion>): Tone {
  if (result.succeeded) return "good";
  return result.error === "Conflict" ? "warning" : "critical";
}

function sectionTitle(selected: string | undefined, entry: SkillEntry | undefined): string {
  if (!selected) return "Select a skill";
  return `${selected}${entry ? ` · version ${String(entry.skill.version)}` : " (new)"}`;
}

export function SkillsPage() {
  const skills = usePolling(engine.skills, "", 60000);
  const [selected, setSelected] = useState<string>();
  const [newId, setNewId] = useState("");
  const [result, setResult] = useState<VersionResult<SkillVersion>>();
  const [busy, setBusy] = useState(false);

  if (skills.error) return <Notice tone="critical">{skills.error}</Notice>;
  if (!skills.data) return <p className="muted">Loading…</p>;
  const entries = skills.data;
  const entry = entries.find((candidate) => candidate.skill.skillId === selected);

  const run = async (action: () => Promise<VersionResult<SkillVersion>>) => {
    setBusy(true);
    const outcome = await action();
    setResult(outcome);
    setBusy(false);
    if (outcome.succeeded) skills.refresh();
  };

  return (
    <>
      <header className="page-header">
        <div>
          <h1>Skills</h1>
          <p>Instructions each Agent follows. Saving creates a new version; active runs keep the version they started with.</p>
        </div>
        <div className="row">
          <input className="input" placeholder="new-skill-id" aria-label="New skill ID" value={newId} onChange={(event) => { setNewId(event.target.value.trim()); }} />
          <Button
            onClick={() => {
              setSelected(newId);
              setNewId("");
            }}
            disabled={!newId || entries.some((candidate) => candidate.skill.skillId === newId)}
          >
            New skill
          </Button>
        </div>
      </header>

      {result && <Notice tone={resultTone(result)}>{[result.message, ...result.problems].join(" ")}</Notice>}

      <div className="split">
        <Section title="All skills">
          <table className="table card" style={{ padding: 0 }}>
            <tbody>
              {entries.map(({ skill, usedBy }) => (
                <tr key={skill.skillId} aria-selected={skill.skillId === selected} onClick={() => { setSelected(skill.skillId); }} style={{ cursor: "pointer" }}>
                  <td className="strong">{skill.skillId}</td>
                  <td>v{skill.version}</td>
                  <td className="muted small">{usedBy.length === 0 ? "Unused" : usedBy.join(", ")}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </Section>

        <Section title={sectionTitle(selected, entry)}>
          {selected ? (
            <SkillEditor
              key={`${selected}@${String(entry?.skill.version)}`}
              skillId={selected}
              entry={entry}
              busy={busy}
              onSave={(text, notes) => { void run(() => engine.saveSkill(selected, entry?.skill.version ?? 0, text, notes)); }}
              onRollback={(current, version) => { void run(() => engine.rollbackSkill(selected, current, version)); }}
            />
          ) : (
            <Empty>Pick a skill to read or edit it.</Empty>
          )}
        </Section>
      </div>
    </>
  );
}

interface SkillEditorProps {
  skillId: string;
  entry: SkillEntry | undefined;
  busy: boolean;
  onSave: (text: string, notes: string) => void;
  onRollback: (current: number, version: number) => void;
}

function SkillEditor({ skillId, entry, busy, onSave, onRollback }: SkillEditorProps) {
  const [text, setText] = useState(entry?.skill.instructions ?? "");
  const [notes, setNotes] = useState("");
  const [history, setHistory] = useState<SkillVersion[]>([]);
  const exists = entry !== undefined;

  useEffect(() => {
    if (exists) engine.skillHistory(skillId).then(setHistory).catch(() => { setHistory([]); });
  }, [skillId, exists]);

  const unchanged = !text.trim() || text.trim() === entry?.skill.instructions.trim();
  return (
    <div className="stack">
      <textarea className="input" rows={18} aria-label="Instructions (Markdown)" value={text} onChange={(event) => { setText(event.target.value); }} style={{ fontFamily: "monospace" }} />
      <div className="row">
        <input className="input" placeholder="What changed and why" aria-label="Version notes" value={notes} onChange={(event) => { setNotes(event.target.value); }} />
        <Button variant="primary" onClick={() => { onSave(text, notes); }} disabled={busy || unchanged}>
          {exists ? "Save new version" : "Create"}
        </Button>
      </div>
      {entry && history.length > 0 && <SkillHistory history={history} current={entry.skill.version} busy={busy} onRollback={(version) => { onRollback(entry.skill.version, version); }} />}
    </div>
  );
}

function SkillHistory({ history, current, busy, onRollback }: { history: SkillVersion[]; current: number; busy: boolean; onRollback: (version: number) => void }) {
  return (
    <table className="table card" style={{ padding: 0 }}>
      <thead>
        <tr>
          <th>Version</th>
          <th>Saved</th>
          <th>Notes</th>
          <th />
        </tr>
      </thead>
      <tbody>
        {history.map((version) => (
          <tr key={version.version}>
            <td className="strong">
              v{version.version} {version.rolledBackFrom !== null && <Tag>from v{version.rolledBackFrom}</Tag>}
            </td>
            <td>
              {timeAgo(version.createdAt)} · {version.actor}
            </td>
            <td className="muted">{version.notes ?? "—"}</td>
            <td>
              {version.version !== current && (
                <Button variant="ghost" onClick={() => { onRollback(version.version); }} disabled={busy}>
                  Roll back to this
                </Button>
              )}
            </td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}
