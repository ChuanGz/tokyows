import { useMemo, useState } from "react";
import { engine } from "../../../engine-client/client";
import { usePolling } from "../../../engine-client/usePolling";
import { Empty, Notice, Pre, Tag } from "../../../ui/controls";
import { timeAgo } from "../../../ui/format";
import { ProvenanceBadge, SplitPanel } from "../../../ui/SplitPanel";

export function ReportsPanel({ runId }: { runId: string }) {
  const reports = usePolling(() => engine.reports(runId), runId, 10000);
  const [query, setQuery] = useState("");
  const [selectedName, setSelectedName] = useState<string | null>(null);

  const filtered = useMemo(() => {
    const list = reports.data ?? [];
    const term = query.trim().toLowerCase();
    if (!term) return list;
    return list.filter(
      (item) => item.fileName.toLowerCase().includes(term) || item.content.toLowerCase().includes(term),
    );
  }, [reports.data, query]);

  if (reports.error) return <Notice tone="critical">{reports.error}</Notice>;
  if (!reports.data) return <p className="muted">Loading reports…</p>;
  if (reports.data.length === 0) return <Empty>No Analyze (A-*) or Design (D-*) reports written for this run yet.</Empty>;

  const active = filtered.find((item) => item.fileName === selectedName) ?? filtered[0] ?? null;

  return (
    <div className="stack">
      <input
        type="search"
        value={query}
        onChange={(event) => { setQuery(event.target.value); }}
        placeholder="Filter A-* / D-* reports by filename or content…"
        aria-label="Filter reports"
      />
      <SplitPanel
        left={
          filtered.length === 0 ? (
            <Empty>No matching reports.</Empty>
          ) : (
            filtered.map((item) => (
              <button
                key={item.fileName}
                type="button"
                className={active?.fileName === item.fileName ? "primary" : ""}
                style={{ textAlign: "left", justifyContent: "space-between", display: "flex", gap: "0.5rem" }}
                onClick={() => { setSelectedName(item.fileName); }}
              >
                <span style={{ overflow: "hidden", textOverflow: "ellipsis" }}>{item.fileName}</span>
                <Tag tone={item.stagePrefix === "A" ? "warning" : "good"}>{item.stagePrefix}</Tag>
              </button>
            ))
          )
        }
        right={
          active ? (
            <div className="card stack">
              <div className="row" style={{ justifyContent: "space-between", alignItems: "center" }}>
                <strong>{active.fileName}</strong>
                <span className="row">
                  <ProvenanceBadge
                    kind={
                      active.content.includes("Clarification / Decision Needed")
                        ? "open-question"
                        : active.content.includes("## Evidence")
                          ? "verified"
                          : "inferred"
                    }
                  />
                  <span className="muted small">{timeAgo(active.updatedAt)}</span>
                </span>
              </div>
              <Pre>{active.content}</Pre>
            </div>
          ) : (
            <Empty>Select a report to inspect.</Empty>
          )
        }
      />
    </div>
  );
}
