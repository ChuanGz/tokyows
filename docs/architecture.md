# Architecture

TokyoWS runs an agent team through ordered stages and keeps the evidence for
each decision. Each project keeps its settings and state in its own
`project.db`, and agents work directly in the project's repositories.

```mermaid
flowchart LR
    A["React workbench"] --> B["ASP.NET Core API"]
    B --> C["Engine"]
    B --> J["Projects: registry and project settings"]
    C --> R["Runtime contract"]
    C --> X["Connectors contract"]
    R --> S["Runtime: agent CLIs, sandbox, tools"]
    X --> T["Connectors: work items, repositories, GitHub, Jira, Confluence, Bitbucket, Webex"]
    C --> D[("project.db")]
    J --> D
    J --> G["data/projects.json"]
```

| Project | Owns |
| --- | --- |
| `src/Engine` | Runs, stages, gates, decisions, lessons, flows, team, pool, skills, growth, work, repository choice per work item, and the job queue. Each module keeps its contract, domain, and store. |
| `src/RuntimeContract`, `src/Runtime` | Agent attempts through CLI providers, prompts, the sandbox, build and test tools, guidance, and metering. |
| `src/ConnectorsContract`, `src/Connectors` | Local and GitHub work items, repository branches and commits, and platform clients. |
| `src/Api` | Hosting, the project registry and project settings, feature flags, built-in defaults, and HTTP endpoints. |
| `src/web` | The control room UI, project setup, and the Office 3D view. |

| Decision | Reason |
| --- | --- |
| The engine reaches the runtime and connectors only through their contracts. | Providers and platforms can change without touching workflow rules. Architecture tests enforce this. |
| A module uses another module only through its contract. | Each module can change its storage and rules on its own. |
| Every state change and its timeline event commit in one transaction. | A restart never shows a decision without its evidence. |
| Agent work runs as queued jobs with retries. | Long attempts survive a restart and do not block requests. |
| Before each attempt with a working copy, the engine stores the working tree in `refs/tokyows/<run>/<attempt>` without moving HEAD, the branch, or the index. When the attempt errors, for example on a quota limit, its changes since that snapshot become evidence and the retry sees them. | Another model can finish half-done work instead of working blind, and the operator keeps a point to roll back to. |
| Control requests carry the expected run revision and a request ID. | A stale page cannot overwrite a newer decision, and a retried request applies once. |
| Built-in defaults live in code and become a new project's first versions in `project.db`. | One source of truth. A user’s edits are new versions and are never overwritten. |
| Only one project is open at a time. Switching project restarts the host in the same process. | Every service reads one project's settings at start, and no state leaks between projects. |
| Runs work in the configured repository on `feature/<KEY>` and commit when the run is done. | TokyoWS never holds a copy of project source code. |
| With several repositories, an agent picks one per work item and the choice is saved. | A run needs one repository, and the operator should not have to map every item by hand. |
| The model follows the agent CLI found on the machine, with medium effort. | A public project cannot know which plan each user has. See [configuration](configuration.md#model-defaults). |
| Nothing depends on the Office. | Turning the 3D view off changes no run outcome. |
| A lesson is written in the same transaction as the decision that taught it. | A rolled-back decision never leaves a lesson behind, and a second verdict on the same advice replaces the first. |
