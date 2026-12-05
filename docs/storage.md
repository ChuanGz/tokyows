# Local storage

The workbench keeps runs, timelines, decisions, and configuration versions in
one SQLite database. The relations between them are explicit, so an operator
can trust that every piece of evidence belongs to a recorded run and attempt.

```mermaid
erDiagram
    runs ||--o{ run_events : "records"
    runs ||--o{ run_decisions : "gates"
    run_events ||--o| growth_proposals : "failed attempt"
    runs ||--o{ growth_proposals : "source run"
    team_versions ||--|{ team_seats : "assigns"
    pool_versions ||--|{ pool_candidates : "offers"
    flow_versions {
        int revision
        bool feedback
    }
```

```mermaid
flowchart LR
    A["Request reaches a feature"] --> B["Open the database and apply pending migrations"]
    B --> C["Run the feature in one transaction"]
    C -->|Success| D["Commit state, timeline, and evidence together"]
    C -->|Storage fails| E["Roll back and return a retryable 503"]
```

| Decision | Value |
| --- | --- |
| Store the database as `tokyows.db` under `Data__Directory` | Local data stays outside Git and survives restarts. |
| Let each feature declare its own tables | A feature owns its schema. A change to one feature does not affect the other features. |
| Record applied migrations in `schema_migrations` | A newer build upgrades an existing database in order. It never reapplies a step. |
| Save Team, Pool, and Flow as new revisions | Earlier revisions stay readable for audit. A stale revision returns a conflict. |
| Link a Growth proposal to its attempt with a foreign key | A proposal cannot exist without the failed attempt it explains. |
| Keep the run report and sample definition as JSON columns | A pending run resumes with the definition it started with, even after the fixture changes. |
| Enable WAL and foreign keys, and disable connection pooling | Readers continue during writes, the database enforces relations, and the file is released when a request ends. |

Earlier previews stored JSON snapshots in `runs/`, `team/`, `pool/`, `flow/`, and
`growth/`. They are not imported. Start with an empty `Data__Directory`, or
delete those folders after moving to this version.
