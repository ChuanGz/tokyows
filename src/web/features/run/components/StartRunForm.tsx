import { useEffect, useState } from "react";
import { engine, newRequestId } from "../../../engine-client/client";
import { projects } from "../../projects/api";
import { Button, Notice } from "../../../ui/controls";

const placeholders: Record<string, string> = { local: "ECOM-01", jira: "PROJECT-123", github: "ECOM-01" };

function useProjectChoices() {
  const [choices, setChoices] = useState<{ source: string; repositories: string[] }>();
  useEffect(() => {
    let active = true;
    projects.settings().then(
      (settings) => { if (active) setChoices({ source: settings.workItems.provider, repositories: settings.repositories.map((item) => item.key) }); },
      () => { if (active) setChoices({ source: "local", repositories: [] }); },
    );
    return () => { active = false; };
  }, []);
  return choices;
}

export function StartRunForm({ onStarted }: { onStarted: (runId: string) => void }) {
  const choices = useProjectChoices();
  const [picked, setSource] = useState<string>();
  const [repository, setRepository] = useState("");
  const [key, setKey] = useState("");
  const source = picked ?? choices?.source ?? "local";
  const [requestId, setRequestId] = useState(newRequestId);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string>();

  async function submit() {
    setBusy(true);
    setError(undefined);
    try {
      const result = await engine.startRun(source, key.trim(), requestId, repository || null);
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
          <option value="local">Work item files</option>
          <option value="github">GitHub Issues</option>
          <option value="jira">Jira</option>
        </select>
      </label>
      {choices && choices.repositories.length > 1 && (
        <label className="field">
          Repository
          <select
            value={repository}
            onChange={(event) => {
              setRepository(event.target.value);
              setRequestId(newRequestId());
            }}
          >
            <option value="">Chosen by the agent</option>
            {choices.repositories.map((item) => <option key={item} value={item}>{item}</option>)}
          </select>
        </label>
      )}
      <label className="field">
        Work item key
        <input
          value={key}
          onChange={(event) => {
            setKey(event.target.value);
            setRequestId(newRequestId());
          }}
          placeholder={placeholders[source] ?? "KEY-1"}
          required
        />
      </label>
      <Button variant="primary" type="submit" disabled={busy || key.trim().length === 0}>
        {busy ? "Preparing the repository…" : "Start run"}
      </Button>
      {error && (
        <div style={{ flexBasis: "100%" }}>
          <Notice tone="critical">{error}</Notice>
        </div>
      )}
    </form>
  );
}
