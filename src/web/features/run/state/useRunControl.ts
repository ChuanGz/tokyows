import { useState } from "react";
import { engine } from "../../../engine-client/client";
import type { ControlResult, RunControl } from "../../../engine-client/types";

export function useRunControl(runId: string, revision: number, onDone: () => void) {
  const [busy, setBusy] = useState(false);
  const [result, setResult] = useState<ControlResult>();

  async function send(control: RunControl) {
    setBusy(true);
    try {
      const outcome = await engine.control(runId, revision, control);
      setResult(outcome);
      onDone();
      return outcome;
    } finally {
      setBusy(false);
    }
  }

  return { send, busy, result };
}
