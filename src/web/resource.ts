import { useEffect, useState } from "react";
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
