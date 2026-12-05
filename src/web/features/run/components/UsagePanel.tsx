import { engine } from "../../../engine-client/client";
import type { UsageGroup } from "../../../engine-client/types";
import { usePolling } from "../../../engine-client/usePolling";
import { BarList } from "../../../ui/BarList";
import { Empty, Notice, Section } from "../../../ui/controls";
import { compact, duration, humanize, usd } from "../../../ui/format";

const tokens = (group: UsageGroup) => group.totals.inputTokens + group.totals.outputTokens;

export function UsagePanel({ runId }: { runId: string }) {
  const usage = usePolling(() => engine.usage(runId), runId, 10000);

  if (usage.error) return <Notice tone="critical">{usage.error}</Notice>;
  if (!usage.data) return <p className="muted">Loading…</p>;
  const { total, byAgent, byStage } = usage.data;
  if (total.calls === 0) return <Empty>No model calls yet.</Empty>;

  const partial = total.tokensPartial ? "≥ " : "";
  return (
    <>
      <div className="row" style={{ gap: "2rem" }}>
        <Stat label="Model calls" value={String(total.calls)} />
        <Stat label="Tokens in / out" value={`${partial}${compact(total.inputTokens)} / ${compact(total.outputTokens)}`} />
        <Stat label="Cached tokens read" value={`${partial}${compact(total.cacheReadTokens)}`} />
        <Stat label="Cost" value={usd(total.costUsd, total.costPartial)} />
        <Stat label="Model time" value={duration(total.durationMs)} />
      </div>
      {(total.costPartial || total.tokensPartial) && (
        <p className="small muted">Some calls did not report tokens or cost (Codex reports no cost). Values marked ≥ are lower bounds.</p>
      )}

      <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(22rem, 1fr))", gap: "1.5rem", marginTop: "1rem" }}>
        <div className="card">
          <BarList title="Tokens by Agent (input + output)" bars={byAgent.map((group) => bar(group, group.key))} />
        </div>
        <div className="card">
          <BarList title="Tokens by stage (input + output)" bars={byStage.map((group) => bar(group, humanize(group.key)))} />
        </div>
      </div>

      <Section title="Table">
        <UsageTable groups={byAgent} heading="Agent" />
        <div style={{ height: "1rem" }} />
        <UsageTable groups={byStage} heading="Stage" />
      </Section>
    </>
  );
}

function bar(group: UsageGroup, label: string) {
  const value = tokens(group);
  return {
    label,
    value,
    display: `${group.totals.tokensPartial ? "≥ " : ""}${compact(value)}`,
    details: [
      `${String(group.totals.calls)} calls`,
      `${compact(group.totals.inputTokens)} in · ${compact(group.totals.outputTokens)} out`,
      `Cost ${usd(group.totals.costUsd, group.totals.costPartial)}`,
    ],
  };
}

function Stat({ label, value }: { label: string; value: string }) {
  return (
    <div>
      <div className="muted small">{label}</div>
      <div style={{ fontSize: "1.35rem", fontWeight: 700, fontVariantNumeric: "tabular-nums" }}>{value}</div>
    </div>
  );
}

function UsageTable({ groups, heading }: { groups: UsageGroup[]; heading: string }) {
  return (
    <table className="table card" style={{ padding: 0 }}>
      <thead>
        <tr>
          <th>{heading}</th>
          <th className="num">Calls</th>
          <th className="num">Input</th>
          <th className="num">Output</th>
          <th className="num">Cached read</th>
          <th className="num">Cost</th>
          <th className="num">Time</th>
        </tr>
      </thead>
      <tbody>
        {groups.map((group) => (
          <tr key={group.key}>
            <td>{heading === "Stage" ? humanize(group.key) : group.key}</td>
            <td className="num">{group.totals.calls}</td>
            <td className="num">{group.totals.inputTokens.toLocaleString()}</td>
            <td className="num">{group.totals.outputTokens.toLocaleString()}</td>
            <td className="num">{group.totals.cacheReadTokens.toLocaleString()}</td>
            <td className="num">{usd(group.totals.costUsd, group.totals.costPartial)}</td>
            <td className="num">{duration(group.totals.durationMs)}</td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}
