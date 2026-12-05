import type { ReactNode } from "react";
import { Tag } from "./controls";

export type ProvenanceKind = "verified" | "inferred" | "open-question";

const provenanceTone: Record<ProvenanceKind, "good" | "warning" | "neutral"> = {
  verified: "good",
  inferred: "neutral",
  "open-question": "warning",
};

const provenanceLabel: Record<ProvenanceKind, string> = {
  verified: "Verified",
  inferred: "Inferred",
  "open-question": "Open question",
};

export function ProvenanceBadge({ kind }: { kind: ProvenanceKind }) {
  return <Tag tone={provenanceTone[kind]}>{provenanceLabel[kind]}</Tag>;
}

export function SplitPanel({
  left,
  right,
}: {
  left: ReactNode;
  right: ReactNode;
}) {
  return (
    <div
      style={{
        display: "grid",
        gridTemplateColumns: "minmax(220px, 320px) minmax(0, 1fr)",
        gap: "1rem",
        alignItems: "start",
      }}
    >
      <div className="stack" style={{ minWidth: 0 }}>
        {left}
      </div>
      <div className="stack" style={{ minWidth: 0 }}>
        {right}
      </div>
    </div>
  );
}
