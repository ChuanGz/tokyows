import type { ReactNode } from "react";
import { useResource } from "./resource";

export function FeaturePage<T>({
  title, load, children,
}: {
  title: string;
  load: (signal: AbortSignal) => Promise<T>;
  children: (value: T, refresh: () => void) => ReactNode;
}) {
  const { state, refresh } = useResource(load);

  return (
    <section aria-label={title}>
      <div className="page-heading">
        <h1>{title}</h1>
        {state.kind === "ready" && <button className="outline" type="button" onClick={refresh}>Refresh</button>}
      </div>
      {state.kind === "loading" && <p role="status">Loading…</p>}
      {state.kind === "disabled" && <p role="status">{title} is turned off.</p>}
      {state.kind === "error" && (
        <section className="panel">
          <p role="status">Couldn’t load this view.</p>
          <button className="outline" type="button" onClick={refresh}>Try again</button>
        </section>
      )}
      {state.kind === "ready" && children(state.value, refresh)}
    </section>
  );
}
