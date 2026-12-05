import { useState } from "react";
import { engine, newRequestId } from "../../../engine-client/client";
import { Button, Notice } from "../../../ui/controls";

export function StartRunForm({ onStarted }: { onStarted: (runId: string) => void }) {
  const [source, setSource] = useState("local");
  const [key, setKey] = useState("GOAL-1");
  const [requestId, setRequestId] = useState(newRequestId);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string>();

  async function submit() {
    setBusy(true);
    setError(undefined);
    try {
      const result = await engine.startRun(source, key.trim(), requestId);
      if (result.succeeded && result.runId) {
        setRequestId(newRequestId());
        onStarted(result.runId);
      } else {
        setError(result.message);
      }
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : String(reason));
    } finally {
      setBusy(false);
    }
  }

  return (
    <form className="card row" onSubmit={(event) => { event.preventDefault(); void submit(); }} style={{ alignItems: "end" }}>
      <label className="field">
        Source
        <select
          value={source}
          onChange={(event) => {
            setSource(event.target.value);
            setRequestId(newRequestId());
          }}
        >
          <option value="local">Local work items</option>
          <option value="jira">Jira</option>
        </select>
      </label>
      <label className="field">
        Work item key
        <input
          value={key}
          onChange={(event) => {
            setKey(event.target.value);
            setRequestId(newRequestId());
          }}
          placeholder={source === "jira" ? "PROJECT-123" : "GOAL-1"}
          required
        />
      </label>
      <Button variant="primary" type="submit" disabled={busy || key.trim().length === 0}>
        {busy ? "Preparing working copy…" : "Start run"}
      </Button>
      {error && (
        <div style={{ flexBasis: "100%" }}>
          <Notice tone="critical">{error}</Notice>
        </div>
      )}
    </form>
  );
}
