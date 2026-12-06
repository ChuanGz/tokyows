# Configuration

TokyoWS keeps no project data in its own folder. Each project has its own
folder with a SQLite database, and you set the project up in the UI under
Settings › Project. Environment variables only choose where things live and
tune the host.

## Startup

```mermaid
flowchart LR
    A["Start the API"] --> B{"Workspace__Demo?"}
    B -->|Yes| C["Open the DEMO project in data/demo"]
    B -->|No| D{"Project__Root set, or a current project in data/projects.json?"}
    D -->|No| E["Show the Projects page only"]
    D -->|Yes| F["Load settings from project.db"]
    C --> F
    F --> G["Apply engine schemas and seed the default flow, team, and skills"]
    G --> H["Write Team Lead notes to the temp runtime folder"]
    H --> I["Start job workers"]
```

Only one project is open at a time. Opening another project, or applying
saved settings, restarts the host inside the same process, and the UI waits
for it to come back.

## Projects

| Item | Where it lives |
| --- | --- |
| Project registry | `tokyows/data/projects.json`: the current project key and each project's key, name, and folder. Git ignores it. |
| Project folder | `<parent of tokyows>/<KEY>` by default, for example `D:\Work\ECOM` when TokyoWS is in `D:\Work\tokyows`. You can pick another folder when you create the project. |
| `project.db` | Every setting and all run state for the project. See [storage](storage.md). |
| `repos/` | Repositories that TokyoWS clones for you. Linked repositories stay where you cloned them. |
| `work-items/` | Offline work items as Markdown files, for example `ECOM-01.md`. |
| Runtime folder | `%TEMP%/tokyows/<KEY>`: scratch space for agent calls and the Team Lead notes. TokyoWS can recreate it. |

A project key has 2 to 10 upper-case letters or digits and starts with a
letter.

## Project settings

| Area | What you set | Notes |
| --- | --- | --- |
| Repositories | Key, path to a cloned repository or a URL to clone into `repos/`, default branch | The path must be the root of a Git working tree. Removing a repository never deletes its folder. |
| Work items | Offline (a folder of Markdown files) or online (GitHub Issues or Jira) | Offline reads `work-items/` unless you choose another folder. |
| Repository per work item | One repository for every item, or let an agent choose | With several repositories, an agent reads them and picks one per work item. The choice is saved and reused. You can override it when you start a run. |
| GitHub Issues | Owner, repository, optional token variable, optional label filter | Uses your `gh` login first, then the token from the named environment variable. |
| Jira | Site URL, project keys, token variable | Reads work items and posts updates when permitted. |
| Team Lead guidance | Knowledge, decisions, and lessons the Team Lead stand-in reads | Stored as text in `project.db`. |

TokyoWS never stores a token. A setting whose name contains `token` is
rejected unless it is `tokenEnv`, the name of the environment variable that
holds the token.

## Runs on your repository

```mermaid
flowchart LR
    A["Start a run for ECOM-01"] --> B["Pick the repository"]
    B --> C["Switch to feature/ECOM-01, or create it from the default branch"]
    C --> D["Agents analyse, design, implement, and verify in the repository"]
    D --> E["Run reaches Done"]
    E --> F["Commit all changes on feature/ECOM-01"]
```

TokyoWS runs one run at a time on a repository. It does not push, merge, or
open pull requests.

## GitHub Issues

Settings › Project › GitHub Issues has two actions:

| Action | Effect |
| --- | --- |
| Create issues from work items | Creates one issue per offline work item, titled `<KEY>: <title>`. An existing issue with the same key prefix is linked instead, so running it again creates no duplicates. |
| Check connection | Connected only when TokyoWS can sign in, has issue access on the repository, and finds an issue for every offline work item. |

## Model defaults

```mermaid
flowchart LR
    A["Project opens"] --> B{"Agent CLI on PATH?"}
    B -->|claude| C["Model sonnet"]
    B -->|codex| D["CLI default model"]
    B -->|agy| E["CLI default model"]
    B -->|None| F["Scripted provider"]
    C --> G["Effort medium"]
    D --> G
    E --> G
```

The default team uses a mid-tier model and medium effort. Edit the team in
the Team view; TokyoWS saves it as a new version in `project.db`.

## Host settings

| Setting | Default | Effect |
| --- | --- | --- |
| `Data__Directory` | `tokyows/data` | Holds `projects.json` and the demo project. |
| `Projects__Parent` | The parent folder of `tokyows` | Default parent folder for new projects. |
| `Project__Root` | The current project in `projects.json` | Opens this project folder at start. |
| `Workspace__Demo` | `false` | Opens the DEMO project with scripted replies and replays the [Goal Tracker sprint](demo-sprint.md). |
| `Workspace__Workers` | `2` | Number of background job workers. `0` disables them. |
| `Workspace__Operator__Name`, `__Role`, `__Token` | Empty, `Operator`, none | Who appears as the operator. With a token, every `POST`, `PUT`, and `DELETE` under `/api` needs the same value in the `X-TokyoWS-Operator-Token` header. The workbench sends the value saved in the browser's `tokyows.operatorToken` local storage key. Requests addressed to a host other than `localhost` or a loopback address, and state changes from another site's origin, are always refused. |
| `StandIn__Enabled`, `__Provider`, `__Model`, `__Effort`, `__Apply`, `__AllowDecisionAutoApply` | Off | Lets a Team Lead stand-in answer agent questions from the Team Lead guidance. |
| `Runtime__AttemptTimeoutMinutes` | `40` | Stops an agent attempt that runs longer. |
| `Runtime__QuotaCommands__<provider>__0` | None | Command that reports remaining provider quota for the Pool view. |
| `Sandbox__CommandTimeoutSeconds` | `900` | Stops a build or test command that runs longer. |

## Feature flags

Every view is on while a project is open. Set a flag to `false` to hide one.

| Flag | View and API |
| --- | --- |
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
| `Features__Settings` | Settings, `/api/project`, and `/api/doctor` |

`/api/features` and `/api/projects` are always available. A disabled API
returns 404 with the problem type `urn:tokyows:feature-disabled`, and the UI
hides the view.
