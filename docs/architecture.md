# Architecture

TokyoWS runs an agent team through ordered stages and keeps the evidence for
each decision. The playground replays the same idea with recorded samples.

```mermaid
flowchart LR
    A["React workbench"] --> B["ASP.NET Core API"]
    B --> C["Engine"]
    B --> P["Playground"]
    P --> K["Workflow core"]
    C --> R["Runtime contract"]
    C --> X["Connectors contract"]
    R --> S["Runtime: agent CLIs, sandbox, tools"]
    X --> T["Connectors: work items, repositories, Jira, Confluence, Bitbucket, Webex"]
    C --> D[("tokyows.db")]
    P --> E[("playground.db")]
```

| Project | Owns |
| --- | --- |
| `src/Core` | The playground workflow core: step order, gates, and reports. |
| `src/Engine` | Runs, stages, gates, decisions, lessons, flows, team, pool, skills, growth, work, and the job queue. Each module keeps its contract, domain, and store. |
| `src/RuntimeContract`, `src/Runtime` | Agent attempts through CLI providers, prompts, the sandbox, build and test tools, guidance, and metering. |
| `src/ConnectorsContract`, `src/Connectors` | Work items, repository workspaces, and platform clients. |
| `src/Api` | Hosting, feature flags, built-in defaults, and HTTP endpoints. |
| `src/web` | The control room UI, the playground, and the Office 3D view. |

| Decision | Reason |
| --- | --- |
| The engine reaches the runtime and connectors only through their contracts. | Providers and platforms can change without touching workflow rules. Architecture tests enforce this. |
| A module uses another module only through its contract. | Each module can change its storage and rules on its own. |
| Every state change and its timeline event commit in one transaction. | A restart never shows a decision without its evidence. |
| Agent work runs as queued jobs with retries. | Long attempts survive a restart and do not block requests. |
| Control requests carry the expected run revision and a request ID. | A stale page cannot overwrite a newer decision, and a retried request applies once. |
| Built-in defaults are written to the workspace only when missing. | A user’s edits are never overwritten. |
| The model follows the agent CLI found on the machine, with medium effort. | A public project cannot know which plan each user has. See [configuration](configuration.md#model-defaults). |
| Nothing depends on the Office. | Turning the 3D view off changes no run outcome. |
| A lesson is written in the same transaction as the decision that taught it. | A rolled-back decision never leaves a lesson behind, and a second verdict on the same advice replaces the first. |
| Validate the playground step order before a run and snapshot the definition. | An active run keeps its own order. |
