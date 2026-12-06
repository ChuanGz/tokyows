# Local storage

Each project keeps all of its settings and state in one SQLite database,
`<project folder>/project.db`. TokyoWS itself keeps only the project registry,
`tokyows/data/projects.json`. Neither is committed to Git.

| File | Holds |
| --- | --- |
| `tokyows/data/projects.json` | The current project key and each registered project's key, name, folder, and last opened time. |
| `<KEY>/project.db` | Project settings, repositories, integrations, Team Lead guidance, repository choices per work item, stage reports, and all engine state. |

## Project tables

```mermaid
erDiagram
    project ||--o{ project_settings : "has"
    project ||--o{ project_repositories : "links"
    project ||--o{ project_integrations : "connects"
    project ||--o{ team_lead_documents : "guides"
    project_repositories ||--o{ work_item_repositories : "chosen for"
```

| Table | Holds |
| --- | --- |
| `project` | Key, name, and creation time. |
| `project_settings` | Single values such as the work item provider, folder, and repository. |
| `project_repositories` | Key, path, default branch, and whether runs work directly in the repository. |
| `project_integrations` | GitHub, Jira, Confluence, Bitbucket, and Webex settings as JSON. Never a token. |
| `team_lead_documents` | Team Lead knowledge, decisions, and lessons as Markdown text. |
| `work_item_repositories` | Which repository each work item uses, who chose it (operator, agent, default, or only repository), and why. |

## Engine tables

```mermaid
erDiagram
    flow_versions ||--o{ flow_revisions : "revises"
    runs ||--o{ stage_entries : "enters"
    runs ||--o{ stage_attempts : "tries"
    runs ||--o{ stage_reports : "reports"
    runs ||--o{ gates : "pauses at"
    runs ||--o{ decisions : "records"
    runs ||--o{ evidence : "keeps"
    runs ||--o{ event_log : "timeline"
    runs ||--o{ jobs : "queues"
    runs ||--o{ usage_calls : "meters"
    runs ||--o{ lessons : "teaches"
    runs ||--o{ permission_grants : "asks"
    permission_grants ||--o{ permission_audit : "audits"
```

Each engine module declares its own tables. A run ID links a module's rows to
the run, and the event log is the run timeline. Each state change writes its
event in the same transaction. `stage_reports` keeps the analysis (A-) and
design (D-) reports as Markdown, one row per report and work item.

`permission_grants` keeps every command or folder an agent asked for, with who
asked, who granted, rejected, or revoked it, when, and why. A run grant ends
with the run. A project grant lasts until the operator revokes it.
`permission_audit` records each of those actions and every change to a role's
allowed commands. Each row hashes the previous row, and triggers refuse
`UPDATE` and `DELETE`, so the operator can select the full history later:

```sql
SELECT at, actor, action, permission_id, detail FROM permission_audit ORDER BY sequence;
```

| Decision | Value |
| --- | --- |
| One database per project | Moving or deleting a project folder moves or deletes everything about it. |
| Defaults live in code | A new project gets the default flow, team, skills, and Team Lead guidance as its first versions. No configuration file is written. |
| Let each module declare its own tables | A module owns its schema. A change to one module does not affect the others. |
| Apply idempotent `CREATE ... IF NOT EXISTS` schemas at start | A newer build upgrades an existing database without reapplying a step. |
| Save the flow, team, pool, skills, and domain rules as new versions | Earlier versions stay readable for audit. A stale version returns a conflict. |
| Keep reports and definitions as JSON or Markdown columns | A pending run resumes with the definition it started with. |
| Keep permission history append-only and hash-chained | The operator answers for every grant, so no row can be changed or removed without breaking the chain. |
| Enable WAL and foreign keys | Readers continue during writes, and SQLite enforces every declared relation. |
| Release the database file when the host stops | Switching project and restarting can move or delete the project folder. |

## Files outside the database

| Path | Why it is a file |
| --- | --- |
| Repositories | Source code belongs to you and your Git remote. Runs work in the repository on a `feature/<KEY>` branch. |
| `<KEY>/work-items/*.md` | Offline mode reads a folder of Markdown files by definition. |
| `%TEMP%/tokyows/<KEY>` | Scratch space for agent calls and a copy of the Team Lead guidance that agents read. TokyoWS rewrites it at start. |
