import { useEffect, useRef, useState } from "react";
import { FeatureDisabledError } from "./api";

export type Resource<T> =
  | { kind: "loading" }
  | { kind: "disabled" }
  | { kind: "error" }
  | { kind: "ready"; value: T };

export function useResource<T>(load: (signal: AbortSignal) => Promise<T>) {
  const [state, setState] = useState<Resource<T>>({ kind: "loading" });
  const [revision, setRevision] = useState(0);

  useEffect(() => {
    const request = new AbortController();
    void load(request.signal).then(
      (value) => {
        if (!request.signal.aborted) setState({ kind: "ready", value });
      },
      (error: unknown) => {
        if (request.signal.aborted) return;
        setState({ kind: error instanceof FeatureDisabledError ? "disabled" : "error" });
      },
    );
    return () => { request.abort(); };
  }, [load, revision]);

  function refresh() {
    setState({ kind: "loading" });
    setRevision((value) => value + 1);
  }

  return { state, refresh };
}

export function useAction(onSuccess: () => void) {
  const [busy, setBusy] = useState(false);
  const [problem, setProblem] = useState("");
  const active = useRef<AbortController>(null);
  useEffect(() => () => { active.current?.abort(); }, []);

  async function submit(action: (signal: AbortSignal) => Promise<unknown>) {
    active.current?.abort();
    const request = new AbortController();
    active.current = request;
    setBusy(true);
    setProblem("");
    try {
      await action(request.signal);
      if (!request.signal.aborted) onSuccess();
    } catch (error) {
      if (!request.signal.aborted) {
        setProblem(error instanceof FeatureDisabledError ? "This feature is turned off." : "Couldn’t save. Refresh and try again.");
      }
    } finally {
      if (!request.signal.aborted) setBusy(false);
    }
  }

  return { submit, busy, problem };
}
