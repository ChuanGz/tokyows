import { useState } from "react";
import type { SubmitEvent } from "react";
import { engine } from "../../../engine-client/client";
import type { KnowledgeSearch } from "../../../engine-client/types";
import { Button, Empty, Notice, Section } from "../../../ui/controls";
import { HitList } from "../components/HitList";
import { TeamLeadCards } from "../components/TeamLeadCards";

export function KnowledgePage() {
  const [query, setQuery] = useState("");
  const [result, setResult] = useState<KnowledgeSearch>();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string>();

  async function search() {
    if (query.trim().length === 0) return;
    setBusy(true);
    setError(undefined);
    try {
      setResult(await engine.knowledge(query.trim()));
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : String(reason));
    } finally {
      setBusy(false);
    }
  }

  return (
    <>
      <header className="page-header">
        <div>
          <h1>Knowledge</h1>
          <p>Searches local work items, Jira, and Confluence. The Analyst gets the same results as context.</p>
        </div>
      </header>

      <form className="row" onSubmit={(event: SubmitEvent<HTMLFormElement>) => { event.preventDefault(); void search(); }}>
        <input className="input" style={{ flex: 1, minWidth: "16rem" }} value={query} onChange={(event) => { setQuery(event.target.value); }} placeholder="Search, for example “goal”" aria-label="Search" />
        <Button variant="primary" type="submit" disabled={busy}>
          {busy ? "Searching…" : "Search"}
        </Button>
      </form>

      {query.trim().length === 0 ? <TeamLeadCards /> : <SearchOutcome error={error} result={result} />}
    </>
  );
}

function SearchOutcome({ error, result }: { error: string | undefined; result: KnowledgeSearch | undefined }) {
  return (
    <>
      {error && <Notice tone="critical">{error}</Notice>}

      {result && (
        <>
          {result.failures.map((failure) => (
            <Notice key={failure.source} tone="warning">
              {failure.source} could not be searched ({failure.kind}): {failure.message}
            </Notice>
          ))}
          <Section title={`${String(result.hits.length)} results for “${result.query}”`}>
            {result.hits.length === 0 ? <Empty>No results.</Empty> : <HitList hits={result.hits} />}
          </Section>
        </>
      )}
    </>
  );
}
