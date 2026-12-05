import { attemptStateLabel, attemptStateTone } from "../../../engine-client/labels";
import type { AgentActivity } from "../../../engine-client/types";
import { Empty, Tag } from "../../../ui/controls";
import { timeAgo } from "../../../ui/format";

export function AgentActivityList({ agents }: { agents: AgentActivity[] }) {
  if (agents.length === 0) {
    return <Empty>No Agent has worked yet. Start a run to put the team to work.</Empty>;
  }

  const sorted = [...agents].sort(
    (a, b) =>
      a.stageNumber - b.stageNumber
      || (a.area ?? "").localeCompare(b.area ?? "")
      || a.agentLabel.localeCompare(b.agentLabel),
  );

  return (
    <table className="table card" style={{ padding: 0 }}>
      <thead>
        <tr>
          <th>Agent</th>
          <th>Status</th>
          <th>Stage</th>
          <th>Latest</th>
          <th>When</th>
        </tr>
      </thead>
      <tbody>
        {sorted.map((agent) => (
          <tr key={agent.agentLabel}>
            <td className="strong nowrap">{agent.agentLabel}</td>
            <td>
              <Tag tone={attemptStateTone[agent.state]}>{attemptStateLabel[agent.state]}</Tag>
            </td>
            <td className="nowrap">
              <a href={`#/runs/${agent.runId}`}>
                {agent.stageNumber} · {agent.stageName}
                {agent.area ? ` (${agent.area})` : ""}
              </a>
            </td>
            <td className="small">{agent.summary ?? "…"}</td>
            <td className="muted small">{timeAgo(agent.updatedAt)}</td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}
