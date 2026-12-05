import { useState } from "react";
import { engine } from "../../../engine-client/client";
import type { ConnectionInfo, ConnectionsView, DomainProfile, DomainProfileSummary, DomainRule, ImpactRoute, ProbeResult, VersionResult } from "../../../engine-client/types";
import { usePolling } from "../../../engine-client/usePolling";
import { Button, Empty, Notice, Section, Tag } from "../../../ui/controls";
import type { Tone } from "../../../ui/controls";
import { splitList, timeAgo } from "../../../ui/format";
import { emptyRule, lines, probeTone, removeRule, renameRule, rulesProblems, sameRules } from "../state/rulesDraft";

type ListField = "paths" | "checklist";

interface Probing {
  probes: Record<string, ProbeResult>;
  probing: string | undefined;
  onProbe: (name: string) => Promise<void>;
}

export function ConnectPage() {
  const view = usePolling(engine.connections, "", 60000);
  if (view.error) return <Notice tone="critical">{view.error}</Notice>;
  if (!view.data) return <p className="muted">Loading…</p>;
  return <ConnectView data={view.data} refresh={view.refresh} />;
}

function useProbing(): Probing {
  const [probes, setProbes] = useState<Record<string, ProbeResult>>({});
  const [probing, setProbing] = useState<string>();
  const onProbe = async (name: string) => {
    setProbing(name);
    try {
      const probe = await engine.probeConnection(name);
      setProbes((earlier) => ({ ...earlier, [probe.name]: probe }));
    } finally {
      setProbing(undefined);
    }
  };
  return { probes, probing, onProbe };
}

function ConnectView({ data, refresh }: { data: ConnectionsView; refresh: () => void }) {
  const probing = useProbing();
  const repositories = data.connections.filter((connection) => connection.kind === "Repository");
  const platforms = data.connections.filter((connection) => connection.kind === "Platform");
  const repositoryKeys = repositories.map((repository) => repository.name);

  const onProbeAll = async () => {
    for (const connection of data.connections) await probing.onProbe(connection.name);
  };

  return (
    <>
      <header className="page-header">
        <div>
          <h1>Connect</h1>
          <p>Where Agents read code and context, and which domain checklists a change brings with it. Tokens stay in environment variables and are never shown.</p>
        </div>
        <div className="row">
          <Button onClick={() => { void onProbeAll(); }} disabled={probing.probing !== undefined}>
            {probing.probing ? `Checking ${probing.probing}…` : "Check all"}
          </Button>
        </div>
      </header>

      <RepositoriesSection repositories={repositories} probing={probing} />
      <PlatformsSection platforms={platforms} probing={probing} />
      <DomainRulesSection rules={data.rules} repositoryKeys={repositoryKeys} refresh={refresh} />
      <RoutingSection repositoryKeys={repositoryKeys} />
      <VersionsSection history={data.history} />
    </>
  );
}

function CheckButton({ name, probing }: { name: string; probing: Probing }) {
  return (
    <Button variant="ghost" onClick={() => { void probing.onProbe(name); }} disabled={probing.probing !== undefined}>
      Check
    </Button>
  );
}

function RepositoriesSection({ repositories, probing }: { repositories: ConnectionInfo[]; probing: Probing }) {
  return (
    <Section title="Repositories">
      <table className="table card" style={{ padding: 0 }}>
        <thead>
          <tr>
            <th>Key</th>
            <th>Local path</th>
            <th>Repositories in the working copy</th>
            <th>Status</th>
            <th />
          </tr>
        </thead>
        <tbody>
          {repositories.map((repository) => (
            <tr key={repository.name}>
              <td className="strong">{repository.name}</td>
              <td className="muted small">{repository.location}</td>
              <td>{repository.members.length === 0 ? <span className="muted">One</span> : repository.members.join(", ")}</td>
              <td>
                <ProbeCell probe={probing.probes[repository.name]} />
              </td>
              <td>
                <CheckButton name={repository.name} probing={probing} />
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </Section>
  );
}

function TokenCell({ platform }: { platform: ConnectionInfo }) {
  if (!platform.tokenEnv) return <td className="small">—</td>;
  return (
    <td className="small">
      <>
        <code>{platform.tokenEnv}</code> <Tag tone={platform.tokenPresent ? "good" : "warning"}>{platform.tokenPresent ? "Set" : "Not set"}</Tag>
      </>
    </td>
  );
}

function PlatformsSection({ platforms, probing }: { platforms: ConnectionInfo[]; probing: Probing }) {
  return (
    <Section title="Platforms">
      <table className="table card" style={{ padding: 0 }}>
        <thead>
          <tr>
            <th>Platform</th>
            <th>Base URL</th>
            <th>Token</th>
            <th>Permitted</th>
            <th>Status</th>
            <th />
          </tr>
        </thead>
        <tbody>
          {platforms.map((platform) => (
            <tr key={platform.name}>
              <td className="strong">
                {platform.name} {!platform.enabled && <Tag>Off</Tag>}
              </td>
              <td className="muted small">{platform.location || "—"}</td>
              <TokenCell platform={platform} />
              <td className="small">{platform.permittedOperations.join(", ") || "—"}</td>
              <td>
                <ProbeCell probe={probing.probes[platform.name]} />
              </td>
              <td>
                <CheckButton name={platform.name} probing={probing} />
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </Section>
  );
}

function resultTone(result: VersionResult<DomainProfile>): Tone {
  if (result.succeeded) return "good";
  return result.error === "Conflict" ? "warning" : "critical";
}

function useRulesDraft(rules: DomainProfile) {
  const [draft, setDraft] = useState<DomainRule[]>(rules.domains);
  const [texts, setTexts] = useState<Record<string, string>>({});
  const [syncedVersion, setSyncedVersion] = useState(rules.version);
  const dirty = !sameRules(draft, rules.domains);
  if (syncedVersion !== rules.version) {
    setSyncedVersion(rules.version);
    if (!dirty) {
      setDraft(rules.domains);
      setTexts({});
    }
  }
  return { draft, setDraft, texts, setTexts, dirty };
}

function DomainRulesSection({ rules, repositoryKeys, refresh }: { rules: DomainProfile; repositoryKeys: string[]; refresh: () => void }) {
  const { draft, setDraft, texts, setTexts, dirty } = useRulesDraft(rules);
  const [notes, setNotes] = useState("");
  const [result, setResult] = useState<VersionResult<DomainProfile>>();
  const [saving, setSaving] = useState(false);
  const problems = rulesProblems(draft, repositoryKeys);

  const update = (index: number, change: Partial<DomainRule>) => { setDraft(draft.map((rule, at) => (at === index ? { ...rule, ...change } : rule))); };
  const textOf = (index: number, field: ListField) => texts[`${String(index)}:${field}`] ?? draft[index]?.[field].join("\n") ?? "";
  const setList = (index: number, field: ListField, text: string) => {
    setTexts({ ...texts, [`${String(index)}:${field}`]: text });
    update(index, { [field]: lines(text) });
  };

  const onSave = async () => {
    setSaving(true);
    const outcome = await engine.saveDomainRules(rules.version, draft, notes);
    setResult(outcome);
    setSaving(false);
    if (outcome.succeeded) {
      setNotes("");
      setTexts({});
      refresh();
    }
  };

  return (
    <Section
      title={`Domain rules · version ${String(rules.version)}`}
      aside={
        <div className="row">
          <Button onClick={() => { setDraft([...draft, emptyRule(draft, repositoryKeys[0] ?? "")]); }}>Add domain</Button>
          {dirty && (
            <Button
              onClick={() => {
                setDraft(rules.domains);
                setTexts({});
              }}
            >
              Discard
            </Button>
          )}
          <input className="input" placeholder="What changed and why" aria-label="Version notes" value={notes} onChange={(event) => { setNotes(event.target.value); }} />
          <Button variant="primary" onClick={() => { void onSave(); }} disabled={!dirty || problems.length > 0 || saving}>
            {saving ? "Saving…" : "Save new version"}
          </Button>
        </div>
      }
    >
      <p className="muted small">
        When work touches a domain's paths (from the working-copy diff or paths cited in outputs), Analyze, Design, Implement, Verify, and Review get its checklist, plus the checklists of related domains in other
        repositories.
      </p>
      {result && <Notice tone={resultTone(result)}>{[result.message, ...result.problems].join(" ")}</Notice>}
      {dirty && problems.map((problem) => <Notice key={problem} tone="warning">{problem}</Notice>)}
      {draft.length === 0 && <Empty>No domain rules yet. Add one to route changes to their checklists.</Empty>}
      <div className="stack">
        {draft.map((rule, index) => (
          <RuleCard
            key={index}
            rule={rule}
            repositoryKeys={repositoryKeys}
            onRename={(key) => { setDraft(renameRule(draft, rule.key, key)); }}
            onRemove={() => { setDraft(removeRule(draft, rule.key)); }}
            onChange={(change) => { update(index, change); }}
            textOf={(field) => textOf(index, field)}
            onList={(field, text) => { setList(index, field, text); }}
          />
        ))}
      </div>
    </Section>
  );
}

function RuleCard({ rule, repositoryKeys, onRename, onRemove, onChange, textOf, onList }: {
  rule: DomainRule;
  repositoryKeys: string[];
  onRename: (key: string) => void;
  onRemove: () => void;
  onChange: (change: Partial<DomainRule>) => void;
  textOf: (field: ListField) => string;
  onList: (field: ListField, text: string) => void;
}) {
  return (
    <article className="card stack">
      <div className="spread">
        <div className="row">
          <input className="input" aria-label="Domain key" value={rule.key} onChange={(event) => { onRename(event.target.value.trim().toLowerCase()); }} />
          <input className="input" aria-label="Domain name" placeholder="Name" value={rule.name} onChange={(event) => { onChange({ name: event.target.value }); }} />
        </div>
        <Button variant="danger" onClick={onRemove}>
          Remove
        </Button>
      </div>
      <div className="row small">
        <span className="muted">Repositories:</span>
        {repositoryKeys.map((key) => (
          <label key={key} className="row">
            <input
              type="checkbox"
              checked={rule.repositories.includes(key)}
              onChange={(event) => { onChange({ repositories: event.target.checked ? [...rule.repositories, key] : rule.repositories.filter((repository) => repository !== key) }); }}
            />
            {key}
          </label>
        ))}
      </div>
      <div className="row" style={{ alignItems: "start" }}>
        <label className="field" style={{ flex: 1 }}>
          Path patterns (regex, one per line; empty = whole repository)
          <textarea rows={3} style={{ fontFamily: "monospace" }} value={textOf("paths")} onChange={(event) => { onList("paths", event.target.value); }} />
        </label>
        <label className="field" style={{ flex: 1 }}>
          Checklist (one item per line)
          <textarea rows={3} value={textOf("checklist")} onChange={(event) => { onList("checklist", event.target.value); }} />
        </label>
      </div>
      <label className="field">
        Related domains (comma-separated keys)
        <input className="input" value={rule.relationships.join(", ")} onChange={(event) => { onChange({ relationships: splitList(event.target.value).map((key) => key.toLowerCase()) }); }} />
      </label>
    </article>
  );
}

function RoutingSection({ repositoryKeys }: { repositoryKeys: string[] }) {
  const [previewRepository, setPreviewRepository] = useState("");
  const [previewText, setPreviewText] = useState("");
  const [preview, setPreview] = useState<ImpactRoute>();

  const onPreview = async () => {
    const repository = previewRepository || repositoryKeys[0];
    if (repository) setPreview(await engine.previewRoute(repository, previewText));
  };

  return (
    <Section title="Try the routing">
      <div className="stack">
        <div className="row">
          <select aria-label="Repository" value={previewRepository || repositoryKeys[0]} onChange={(event) => { setPreviewRepository(event.target.value); }}>
            {repositoryKeys.map((key) => (
              <option key={key}>{key}</option>
            ))}
          </select>
          <Button onClick={() => { void onPreview(); }}>Route</Button>
          <span className="muted small">Uses the saved rules.</span>
        </div>
        <textarea rows={4} placeholder="Paste changed paths or text that cites files, e.g. src/goals.ts" value={previewText} onChange={(event) => { setPreviewText(event.target.value); }} />
        {preview && preview.domains.length === 0 && <Empty>No domain matches {preview.paths.length === 0 ? "(no paths found)" : preview.paths.join(", ")}.</Empty>}
        {preview?.domains.map((domain) => (
          <div className="card" key={domain.key}>
            <span className="strong">{domain.name}</span> {domain.related && <Tag tone="info">Related</Tag>} <span className="muted small">{domain.reason}</span>
            <ul>
              {domain.checklist.map((item) => (
                <li key={item}>{item}</li>
              ))}
            </ul>
          </div>
        ))}
      </div>
    </Section>
  );
}

function VersionsSection({ history }: { history: DomainProfileSummary[] }) {
  return (
    <Section title="Versions">
      <table className="table card" style={{ padding: 0 }}>
        <tbody>
          {history.map((entry) => (
            <tr key={entry.version}>
              <td className="strong">v{entry.version}</td>
              <td>{entry.domains} domains</td>
              <td>
                {timeAgo(entry.createdAt)} · {entry.actor}
              </td>
              <td className="muted">{entry.notes ?? "—"}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </Section>
  );
}

function ProbeCell({ probe }: { probe: ProbeResult | undefined }) {
  if (!probe) return <span className="muted small">Not checked</span>;
  return (
    <span className="small">
      <Tag tone={probeTone(probe)}>{probe.status}</Tag> {probe.detail}
    </span>
  );
}
