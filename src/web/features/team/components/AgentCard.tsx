import type { AgentProfile, PermissionMode, PoolProvider, Tier } from "../../../engine-client/types";
import { Details } from "../../../ui/controls";
import { splitList } from "../../../ui/format";
import { useState } from "react";
import { coreSkillsFor, parseSkillList, switchProvider, unknownSkills, withTier } from "../state/teamDraft";

const modes: PermissionMode[] = ["read-only", "workspace-run", "workspace-write"];
const tiers: Tier[] = ["T1", "T2", "T3", "T4"];
const tierFields = ["tier", "minTier", "maxTier"] as const;

type Change = (change: (agent: AgentProfile) => AgentProfile) => void;

export function AgentCard({ agent, providers, library, edited, onChange }: { agent: AgentProfile; providers: PoolProvider[]; library?: string[] | undefined; edited: boolean; onChange: Change }) {
  const provider = providers.find((candidate) => candidate.name === agent.provider);
  const set = (change: Partial<AgentProfile>) => { onChange((current) => ({ ...current, ...change })); };
  return (
    <div className="card stack">
      <div className="spread">
        <div className="row">
          <input className="input" aria-label={`Name of ${agent.id}`} placeholder={agent.roleKey === "team-lead" ? "Optional name" : undefined} value={agent.name} onChange={(event) => { set({ name: event.target.value }); }} />
          {agent.name && <span aria-hidden="true">·</span>}
          <input className="input" aria-label={`Role title of ${agent.id}`} value={agent.roleTitle} onChange={(event) => { set({ roleTitle: event.target.value }); }} />
        </div>
        <span className="muted small">{edited ? "Edited" : agent.profileVersion}</span>
      </div>
      <div className="row">
        <label className="field">
          Provider
          <select
            value={agent.provider}
            onChange={(event) => {
              const next = providers.find((candidate) => candidate.name === event.target.value);
              if (next) onChange((current) => switchProvider(current, next));
            }}
          >
            {providers.map((candidate) => (
              <option key={candidate.name} value={candidate.name} disabled={!candidate.enabled}>
                {candidate.name}
                {candidate.enabled ? "" : " (disabled)"}
              </option>
            ))}
          </select>
        </label>
        <label className="field">
          Model
          <select value={agent.model} onChange={(event) => { set({ model: event.target.value }); }}>
            <Options values={[agent.model, ...(provider?.models ?? [])]} />
          </select>
        </label>
        <label className="field">
          Effort
          <select value={agent.effort} onChange={(event) => { set({ effort: event.target.value }); }}>
            <Options values={[agent.effort, ...(provider?.efforts ?? [])]} />
          </select>
        </label>
        <label className="field">
          Permissions
          <select value={agent.permissionMode} onChange={(event) => { set({ permissionMode: event.target.value as PermissionMode }); }}>
            <Options values={modes} />
          </select>
        </label>
        <label className="field">
          Tier (default · min · max)
          <span className="row">
            {tierFields.map((field) => (
              <select key={field} aria-label={`${field} of ${agent.id}`} value={agent[field] ?? ""} onChange={(event) => { onChange((current) => withTier(current, field, event.target.value)); }}>
                {field === "tier" && <option value="">Own model only</option>}
                <Options values={tiers} />
              </select>
            ))}
          </span>
        </label>
        <SkillsField agent={agent} library={library} set={set} />
      </div>
      <AgentDetails agent={agent} set={set} />
    </div>
  );
}

function SkillsField({ agent, library, set }: { agent: AgentProfile; library?: string[] | undefined; set: (change: Partial<AgentProfile>) => void }) {
  const saved = agent.skills.join(", ");
  const [text, setText] = useState(saved);
  const [seen, setSeen] = useState(saved);
  if (saved !== seen) {
    setSeen(saved);
    if (parseSkillList(text).join(", ") !== saved) setText(saved);
  }
  const unknown = unknownSkills(agent.skills, library);
  const core = coreSkillsFor(agent.roleKey);
  return (
    <div className="field">
      <label className="field">
        Skills
        <input
          className="input"
          value={text}
          placeholder="state-transition-testing.md, async-behavior-testing.md"
          onChange={(event) => {
            setText(event.target.value);
            set({ skills: parseSkillList(event.target.value) });
          }}
          onBlur={() => { setText(agent.skills.join(", ")); }}
        />
      </label>
      {core.length > 0 && (
        <p className="muted small" aria-label={`Mandatory core of ${agent.id}`}>
          Mandatory core, always active: {core.map((skill) => `${skill.id} (${skill.version})`).join(", ")}. Custom skills below are added to it.
        </p>
      )}
      {unknown.length > 0 && (
        <p className="small" role="alert">
          Not in the Skills library: {unknown.join(", ")}. Put each file in the skills directory or create it on the Skills screen.
        </p>
      )}
    </div>
  );
}

function Options({ values }: { values: string[] }) {
  return (
    <>
      {[...new Set(values)].map((value) => (
        <option key={value} value={value}>
          {value}
        </option>
      ))}
    </>
  );
}

function AgentDetails({ agent, set }: { agent: AgentProfile; set: (change: Partial<AgentProfile>) => void }) {
  return (
    <Details summary="Personality, commands, tools, and memory">
      <div className="stack">
        <label className="field">
          Traits
          <textarea rows={2} value={agent.traits} onChange={(event) => { set({ traits: event.target.value }); }} />
        </label>
        <label className="field">
          Working style
          <textarea rows={2} value={agent.style} onChange={(event) => { set({ style: event.target.value }); }} />
        </label>
        <label className="field">
          Allowed commands (one per line)
          <textarea rows={3} value={agent.allowedCommands.join("\n")} onChange={(event) => { set({ allowedCommands: event.target.value.split("\n").map((line) => line.trim()).filter(Boolean) }); }} />
        </label>
        <label className="field">
          Analysis tools
          <input className="input" value={agent.tools.join(", ")} onChange={(event) => { set({ tools: splitList(event.target.value) }); }} />
        </label>
        <label className="field">
          Memory files (workspace-relative)
          <input className="input" value={agent.memory.join(", ")} onChange={(event) => { set({ memory: splitList(event.target.value) }); }} />
        </label>
      </div>
    </Details>
  );
}
