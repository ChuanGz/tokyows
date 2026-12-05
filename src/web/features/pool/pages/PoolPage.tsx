import { useState } from "react";
import { engine } from "../../../engine-client/client";
import type { PoolProvider, PoolTier, PoolVersion, PoolView, QuotaSnapshot, Tier, VersionResult } from "../../../engine-client/types";
import { usePolling } from "../../../engine-client/usePolling";
import { Button, Notice, Section, Tag } from "../../../ui/controls";
import type { Tone } from "../../../ui/controls";
import { formatCandidates, latestQuota, parseCandidates, poolProblems, quotaLabel, quotaTone, samePool, splitList, tierNames, tierProblems } from "../state/poolDraft";

interface ParsedTier {
  tier: PoolTier;
  errors: string[];
}

function parseTiers(savedTiers: PoolTier[], tierText: Record<string, string>): ParsedTier[] {
  return savedTiers.map((tier) => {
    const text = tierText[tier.key];
    if (text === undefined) return { tier, errors: [] };
    const { candidates, errors } = parseCandidates(text);
    return { tier: { key: tier.key, candidates }, errors };
  });
}

function draftState(saved: PoolVersion | undefined, draft: PoolProvider[] | undefined, tierText: Record<string, string>) {
  const savedTiers = fillTiers(saved?.catalog.tiers ?? null);
  const parsedTiers = parseTiers(savedTiers, tierText);
  const tiers = parsedTiers.map((entry) => entry.tier);
  const tiersDirty = JSON.stringify(tiers) !== JSON.stringify(savedTiers);
  const providersDirty = draft !== undefined && saved !== undefined && !samePool(draft, saved.catalog.providers);
  return { parsedTiers, tiers, dirty: providersDirty || tiersDirty };
}

function resultTone(result: VersionResult<PoolVersion>): Tone {
  if (result.succeeded) return "good";
  return result.error === "Conflict" ? "warning" : "critical";
}

export function PoolPage() {
  const pool = usePolling(engine.pool, "", 60000);
  const [draft, setDraft] = useState<PoolProvider[]>();
  const [tierText, setTierText] = useState<Record<string, string>>({});
  const [seenVersion, setSeenVersion] = useState<number>();

  const saved = pool.data?.current;
  const { parsedTiers, tiers, dirty } = draftState(saved, draft, tierText);

  if (saved && saved.version !== seenVersion) {
    setSeenVersion(saved.version);
    if (!dirty) {
      setDraft(saved.catalog.providers);
      setTierText({});
    }
  }

  if (pool.error) return <Notice tone="critical">{pool.error}</Notice>;
  if (!pool.data || !draft || !saved) return <p className="muted">Loading…</p>;

  return (
    <PoolEditor
      view={pool.data}
      draft={draft}
      tiers={tiers}
      tierText={tierText}
      problems={[...poolProblems(draft), ...parsedTiers.flatMap((entry) => entry.errors), ...tierProblems(tiers, draft)]}
      dirty={dirty}
      onDraft={setDraft}
      onTierText={setTierText}
      onSaved={pool.refresh}
    />
  );
}

interface PoolEditorProps {
  view: PoolView;
  draft: PoolProvider[];
  tiers: PoolTier[];
  tierText: Record<string, string>;
  problems: string[];
  dirty: boolean;
  onDraft: (draft: PoolProvider[]) => void;
  onTierText: (text: Record<string, string>) => void;
  onSaved: () => void;
}

function PoolEditor({ view, draft, tiers, tierText, problems, dirty, onDraft, onTierText, onSaved }: PoolEditorProps) {
  const [result, setResult] = useState<VersionResult<PoolVersion>>();
  const [saving, setSaving] = useState(false);
  const [probing, setProbing] = useState<string>();
  const [probed, setProbed] = useState<QuotaSnapshot[]>([]);
  const saved = view.current;
  const quotas = [...probed, ...view.quotas];
  const update = (index: number, change: Partial<PoolProvider>) => { onDraft(draft.map((provider, at) => (at === index ? { ...provider, ...change } : provider))); };

  const onSave = async () => {
    setSaving(true);
    const outcome = await engine.savePool(saved.version, draft, tiers);
    setResult(outcome);
    setSaving(false);
    if (outcome.succeeded) {
      onTierText({});
      onSaved();
    }
  };

  const onProbe = async (provider?: string) => {
    setProbing(provider ?? "all");
    try {
      const readings = await engine.probeQuota(provider);
      setProbed((earlier) => [...readings, ...earlier.filter((quota) => !readings.some((reading) => reading.provider === quota.provider))]);
    } finally {
      setProbing(undefined);
    }
  };

  return (
    <>
      <header className="page-header">
        <div>
          <h1>Pool</h1>
          <p>
            Providers, models, and effort levels Agents may use. Version {saved.version}, saved by {saved.actor}.
          </p>
        </div>
        <div className="row">
          <Button onClick={() => { void onProbe(); }} disabled={probing !== undefined}>
            {probing === "all" ? "Reading quota…" : "Read quota"}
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

      <Section title="Providers">
        <table className="table card" style={{ padding: 0 }}>
          <thead>
            <tr>
              <th>Provider</th>
              <th>Allowed</th>
              <th>Models</th>
              <th>Effort levels</th>
              <th>CLI</th>
              <th>5-hour quota</th>
              <th>Weekly quota</th>
            </tr>
          </thead>
          <tbody>
            {draft.map((provider, index) => (
              <ProviderRow
                key={provider.name}
                provider={provider}
                view={view}
                quota={latestQuota(quotas, provider.name)}
                probing={probing}
                onChange={(change) => { update(index, change); }}
                onProbe={() => { void onProbe(provider.name); }}
              />
            ))}
          </tbody>
        </table>
        <p className="muted small">
          Providers above decide what may be used at all; tiers below decide what the Model Router picks.
        </p>
      </Section>

      <TiersSection tiers={tiers} tierText={tierText} onTierText={onTierText} />
    </>
  );
}

function ResultNotice({ result }: { result: VersionResult<PoolVersion> }) {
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

interface ProviderRowProps {
  provider: PoolProvider;
  view: PoolView;
  quota: QuotaSnapshot | undefined;
  probing: string | undefined;
  onChange: (change: Partial<PoolProvider>) => void;
  onProbe: () => void;
}

function ProviderRow({ provider, view, quota, probing, onChange, onProbe }: ProviderRowProps) {
  const status = view.status.find((candidate) => candidate.provider === provider.name);
  return (
    <tr>
      <td className="strong">{provider.name}</td>
      <td>
        <label className="row">
          <input type="checkbox" checked={provider.enabled} onChange={(event) => { onChange({ enabled: event.target.checked }); }} />
          {provider.enabled ? "Enabled" : "Disabled"}
        </label>
      </td>
      <td>
        <ListInput label={`Models for ${provider.name}`} values={provider.models} onChange={(models) => { onChange({ models }); }} />
      </td>
      <td>
        <ListInput label={`Effort levels for ${provider.name}`} values={provider.efforts} onChange={(efforts) => { onChange({ efforts }); }} />
      </td>
      <td>
        {status ? (
          <span title={status.reason ?? undefined}>
            <Tag tone={status.available ? "good" : "warning"}>{status.available ? "Ready" : "Not installed"}</Tag>
          </span>
        ) : (
          <span className="muted">—</span>
        )}
      </td>
      <td>
        <QuotaCell quota={quota} window="fiveHour" />
      </td>
      <td>
        <QuotaCell quota={quota} window="weekly" />
        <div>
          <Button variant="ghost" className="small" onClick={onProbe} disabled={probing !== undefined}>
            {probing === provider.name ? "Reading…" : "Read now"}
          </Button>
        </div>
      </td>
    </tr>
  );
}

function TiersSection({ tiers, tierText, onTierText }: { tiers: PoolTier[]; tierText: Record<string, string>; onTierText: (text: Record<string, string>) => void }) {
  return (
    <Section title="Capability tiers">
      <div className="stack">
        {tiers.map((tier) => (
          <label className="field card" key={tier.key}>
            <span>
              <span className="strong">{tier.key}</span> <span className="muted">· {tierNames[tier.key]}</span>
            </span>
            <textarea
              rows={3}
              aria-label={`Models for `}
              placeholder="provider / model / effort @ quota-scope (one per line, preferred first)"
              value={tierText[tier.key] ?? formatCandidates(tier.candidates)}
              onChange={(event) => { onTierText({ ...tierText, [tier.key]: event.target.value }); }}
            />
          </label>
        ))}
      </div>
      <p className="muted small">
        Saving writes a new pool version. Agents must use an enabled provider and one of its models and effort levels. For each
        attempt the router starts at the role's tier, puts the Agent's own model first at its default tier, skips quota scopes
        that hit a limit (the scope defaults to the provider; name an account or subscription to separate them), and raises the
        tier only after a technical failure caused by the stage itself. Tiers are a starting configuration, not a benchmark. Quota is
        shown only when a provider reports it; otherwise it says why it is unavailable.
      </p>
    </Section>
  );
}

function ListInput({ label, values, onChange }: { label: string; values: string[]; onChange: (values: string[]) => void }) {
  const joined = values.join("|");
  const [text, setText] = useState(values.join(", "));
  const [seen, setSeen] = useState(joined);
  if (joined !== seen) {
    setSeen(joined);
    if (splitList(text).join("|") !== joined) setText(values.join(", "));
  }
  return (
    <textarea
      className="input"
      aria-label={label}
      rows={2}
      value={text}
      onChange={(event) => {
        setText(event.target.value);
        onChange(splitList(event.target.value));
      }}
    />
  );
}

function QuotaCell({ quota, window }: { quota: QuotaSnapshot | undefined; window: "fiveHour" | "weekly" }) {
  if (!quota) return <span className="muted small">Not read yet</span>;
  if (quota.provenance === "Unavailable") {
    return (
      <span title={quota.detail ?? undefined}>
        <Tag tone="neutral">Unavailable</Tag>
      </span>
    );
  }
  const value = quota[window];
  return <Tag tone={quotaTone(value)}>{quotaLabel(value)}</Tag>;
}

function fillTiers(tiers: PoolTier[] | null): PoolTier[] {
  const keys: Tier[] = ["T1", "T2", "T3", "T4"];
  return keys.map((key) => tiers?.find((tier) => tier.key === key) ?? { key, candidates: [] });
}
