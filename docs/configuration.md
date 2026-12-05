# Configuration

The API reads standard ASP.NET Core configuration. Use environment variables
with `__` between sections, for example `Workspace__Demo=true`.

## Startup

```mermaid
flowchart LR
    A["Start the API"] --> B{"Any engine view enabled?"}
    B -->|No| C["Serve the playground and history only"]
    B -->|Yes| D["Write missing built-in defaults to the workspace"]
    D --> E["Apply engine migrations"]
    E --> F{"Workspace__Demo?"}
    F -->|Yes| G["Replay the Goal Tracker sprint with scripted replies"]
    F -->|No| H["Start job workers"]
    G --> H
```

The engine starts only when at least one engine view flag is on. With only
the playground enabled, the API does not create workspace files or the engine
database.

## Model defaults

```mermaid
flowchart LR
    A["New workspace"] --> B{"Agent CLI on PATH?"}
    B -->|claude| C["Model sonnet"]
    B -->|codex| D["CLI default model"]
    B -->|agy| E["CLI default model"]
    B -->|None| F["Scripted provider"]
    C --> G["Effort medium"]
    D --> G
    E --> G
```

TokyoWS cannot know which agent CLI or plan each user has. The first run
writes a team file that uses a mid-tier model and medium effort. Edit the
team in the Team view, or point `Workspace__Team` to your own file.

## Settings

| Setting | Default | Effect |
| --- | --- | --- |
| `Data__Directory` | Local application data, `TokyoWS` | Holds `playground.db`, `tokyows.db`, scratch files, and run workspaces. |
| `Workspace__Root` | `{Data__Directory}/workspace` | Holds the team, flow, skills, Team Lead notes, local work items, and reports. |
| `Workspace__Demo` | `false` | Uses scripted replies and replays the [Goal Tracker sprint](demo-sprint.md) when the engine database is empty. |
| `Workspace__Id` | `tokyows` | Names the workspace in Home and health responses. |
| `Workspace__Workers` | `2` | Number of background job workers. `0` disables them. |
| `Workspace__Team`, `Workspace__Flow`, `Workspace__Skills` | Built-in files under `defaults/` | Use your own team file, flow file, or skills folder. Paths are relative to the workspace root. |
| `Workspace__DomainRules` | None | Optional domain rules file for impact routing. |
| `Workspace__WorkItems__Directory` | Built-in Goal Tracker items | Folder of local Markdown work items. Setting it turns off the sample items. |
| `Workspace__WorkItems__Repository` | `goal-tracker` with the sample items | Repository key used for local work items. |
| `Workspace__Repositories__0__Key`, `__LocalPath`, `__Members__0`, `__DirectCheckout` | Goal Tracker sample | Repositories that runs may check out. |
| `Workspace__Operator__Name`, `__Role`, `__Token` | Empty, `Operator`, none | Who appears as the operator. With a token, approve, reject, and decide requests need the same value in the `X-TokyoWS-Operator-Token` header. |
| `Integrations__Jira__Enabled`, `__BaseUrl`, `__TokenEnv`, `__PermittedOperations__0` | Off | Read work items and post updates when permitted. The token is read from the named environment variable. |
| `Integrations__Confluence__*`, `Integrations__Bitbucket__*` | Off | Same shape as Jira. Confluence also reads `Spaces__0`. |
| `Integrations__Webex__*`, `Integrations__Webex__RoomId` | Off | Sends notifications to the room when enabled. |
| `StandIn__Enabled`, `__Provider`, `__Model`, `__Effort`, `__Apply`, `__AllowDecisionAutoApply` | Off | Lets a Team Lead stand-in answer agent questions from the Team Lead notes. |
| `Runtime__AttemptTimeoutMinutes` | `40` | Stops an agent attempt that runs longer. |
| `Runtime__QuotaCommands__<provider>__0` | None | Command that reports remaining provider quota for the Pool view. |
| `Sandbox__CommandTimeoutSeconds` | `900` | Stops a build or test command that runs longer. |

## Feature flags

| Flag | View and API |
| --- | --- |
| `Features__WorkflowPlayground` | Playground and `/api/playground` |
| `Features__RunHistory` | Run history and `/api/history` |
| `Features__Home` | Home and `/api/overview` |
| `Features__Runs` | Runs, run detail, and `/api/runs` |
| `Features__Flow` | Flow and `/api/flow` |
| `Features__Knowledge` | Knowledge and `/api/knowledge` |
| `Features__Team` | Team and `/api/team` |
| `Features__Skills` | Skills and `/api/skills` |
| `Features__Work` | Work and `/api/work` |
| `Features__Connect` | Connect and `/api/connections` |
| `Features__Growth` | Growth and `/api/growth` |
| `Features__Pool` | Pool and `/api/pool` |
| `Features__Office` | Office 3D, plus read access to `/api/team`, `/api/overview`, and run timelines |
| `Features__Settings` | Settings and `/api/doctor` |

A missing or invalid value means off. A disabled API returns 404 with the
problem type `urn:tokyows:feature-disabled`, and the UI hides the view.
