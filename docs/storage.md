# Local storage

TokyoWS keeps its state in two SQLite databases under `Data__Directory`. Both
survive restarts and stay outside Git.

| Database | Owner | Holds |
| --- | --- | --- |
| `playground.db` | Playground and run history | Replayed runs, their timelines, and plan decisions. |
| `tokyows.db` | Engine | Runs, stages, attempts, gates, decisions, evidence, lessons, the event log, jobs, and versions of the flow, team, pool, skills, and connections. |

## Playground

```mermaid
erDiagram
    runs ||--o{ run_events : "records"
    runs ||--o{ run_decisions : "gates"
```

```mermaid
flowchart LR
    A["Request reaches the playground"] --> B["Open the database and apply pending migrations"]
    B --> C["Run the change in one transaction"]
    C -->|Success| D["Commit state, timeline, and decision together"]
    C -->|Storage fails| E["Roll back and return a retryable 503"]
```

## Engine

```mermaid
erDiagram
    flow_versions ||--o{ flow_revisions : "revises"
    runs ||--o{ stage_entries : "enters"
    runs ||--o{ stage_attempts : "tries"
    runs ||--o{ gates : "pauses at"
    runs ||--o{ decisions : "records"
    runs ||--o{ evidence : "keeps"
    runs ||--o{ event_log : "timeline"
    runs ||--o{ jobs : "queues"
    runs ||--o{ usage_calls : "meters"
    runs ||--o{ lessons : "teaches"
```

Each engine module declares its own tables. A run ID links a module’s rows to
the run, and the event log is the run timeline. Each state change writes its
event in the same transaction. Only flow revisions declare a foreign key so
far. Declaring the remaining relations is planned follow-up work.

| Decision | Value |
| --- | --- |
| Let each module declare its own tables | A module owns its schema. A change to one module does not affect the others. |
| Playground: record applied migrations in `schema_migrations`. Engine: apply idempotent `CREATE ... IF NOT EXISTS` schemas at start. | A newer build upgrades an existing database without reapplying a step. |
| Save the flow, team, pool, skills, and domain rules as new versions | Earlier versions stay readable for audit. A stale version returns a conflict. |
| Keep reports and definitions as JSON columns | A pending run resumes with the definition it started with. |
| Enable WAL and foreign keys in both databases | Readers continue during writes, and SQLite enforces every declared relation. |
| Release the engine database file when the host stops | Tests and restarts can delete or move the data folder. |

Earlier previews kept Team, Pool, Flow, and Growth tables in the playground
database. The engine now owns those features, and the playground migrations
create only the run tables. Start with an empty `Data__Directory` when you
move from an earlier preview.
