# TokyoWS workbench

The workbench is the control room for an agent team working on one project.
Without an open project it shows only the Projects page, where you create a
project, open an existing project folder, or switch project. The project name
at the top of the navigation opens that page. Each view has a
server-side flag that also controls whether the UI offers it. See
[configuration](configuration.md#feature-flags) for the flag names.

```mermaid
flowchart LR
    A["Pick work in Work or Runs"] --> B["Agents run the flow stages"]
    B --> C{"Gate or question?"}
    C -->|Yes| D["Operator decides in the run view"]
    C -->|No| E["Stage reports and evidence"]
    D --> B
    E --> F["Growth proposes improvements"]
    F --> G["Team, Skills, and Flow get a new version"]
```

## Home

Shows each flow stage with its runs, the agents that are working, and the
items that need the operator first. Use it to decide where to look next.

## Runs

```mermaid
flowchart LR
    A["Start a run for a work item"] --> B["Follow stages, attempts, and timeline"]
    B --> C{"Waiting for the operator?"}
    C -->|Gate| D["Approve or reject with a note"]
    C -->|Question| E["Answer or let the stand-in answer"]
    C -->|Alert| F["Resolve, resume, or cancel"]
    B --> G["Read reports, evidence, usage, and guidance"]
```

When you start a run you choose the work item source and key. If the project
has more than one repository you can also choose the repository; otherwise
the saved choice, the project default, or an agent's choice applies. The run
switches the repository to `feature/<KEY>` and commits there when it is done.

The run page shows stage progress, attempts with their exchanges, evidence,
stage reports, model usage, and Team Lead guidance. Control actions carry the
run revision, so a stale page cannot overwrite a newer decision.

### Permissions

```mermaid
flowchart LR
    A["Agent is refused a command or an outside folder"] --> B["Request is recorded and the run blocks"]
    B --> C{"Operator decides on the Permissions tab"}
    C -->|Grant for this run| D["Resume: the agent gets it until the run ends"]
    C -->|Grant for the project| E["Resume: every later run gets it until revoked"]
    C -->|Reject| F["Resume or cancel without it"]
    D --> G["Run ends and the grant is revoked"]
```

An agent edits files freely inside its working copy. A shell command outside
its role's allowed commands, or a folder outside the working copy, is refused
and becomes a request. The agent also lists what it needs in
`permissionRequests`. Only the operator can grant, reject, or revoke, and no
agent can widen its own rights: a request with shell operators, a whole
drive, a relative path, or the folder that holds the project database is
rejected by the Workflow Engine. Each action, and each change to a role's
allowed commands in Team, is appended to the audit log
(`GET /api/permissions/audit`), which reports whether its hash chain is intact.

## Flow

Edit stages, gates, and the agents that own each stage. The engine validates
a draft before it saves a new revision. Running work keeps the revision it
started with. Roll back to an earlier revision when needed.

## Knowledge

Search workspace knowledge and team lessons, and read the Team Lead cards that
agents use for decisions and conventions.

```mermaid
flowchart LR
    A["Operator decides, rejects a gate with a note, or corrects advice"] --> B["A lesson is recorded with the run"]
    B --> C["Later attempts in the same stage get it as context"]
    B --> D["The Team Lead reads it before advising"]
    B --> E["Knowledge lists it and finds it in search"]
```

A correction to the Team Lead's advice reaches every stage. Other lessons reach
the stage they came from. The run page lists the lessons each run recorded.

## Team

Each agent has a name, a role, a provider, a model, and an effort level.
Saving creates a new team version. The Team Lead appears last and answers
agent questions when the stand-in is enabled.

## Skills

Read and edit the instructions each role uses. Every save keeps a version,
and you can roll back.

### Shared communication core

Every role, including the Team Lead, receives `team-communication` (version
`core-1`) once in every prompt: attempts, refinement, answers, guidance, and
proposal evaluation. It sets the writing rules and the minimum content of a
question, answer, handoff, finding, operator decision, and Team Lead advice.
The effective skills of an agent are `shared + role core + custom`, with
duplicates removed and core IDs reserved. Existing run records, custom skills,
and version history are unchanged. The existing response schemas carry the
participants, evidence, decisions, and next action.

### Analyst and Architect cores

Ren always receives `analyst-core` and Rei always receives `architect-core`
(version `core-1`). The Analyst verifies claims against knowledge and source,
preserves thresholds and exceptions, and raises a sourced operator question
when an unresolved rule such as `total = 0` changes the outcome. The Architect
carries each approved decision into one versioned shared contract that both
engineers receive, maps every criterion to an owner and a check, and returns an
unsatisfiable criterion to Analyze. Permissions, response schemas, short paths,
custom skill assignments, and run evidence are unchanged.

### Implementation and review cores

Kai receives `backend-core`, Aoi `frontend-core`, and Rin `reviewer-core`
(version `core-1`). Engineers read the scope, criteria, source, and shared
contract, make the smallest complete change, record hypothesis, check, result,
and next action when blocked, and hand off exact check results and gaps. Kai
checks validation, authorization, errors, retries, concurrency, and existing
data, and uses storage evidence for persistence claims. Aoi covers loading,
empty, error, retry, and validation states, cleanup, accessibility, and stale
views, and gives the Verifier reproducible flows. Rin stays read-only, gives
each finding a location, trigger, impact, evidence, severity, and root stage,
and flags unsupported claims and verification invalidated by a later edit.

### Verifier core and custom skills

The Verifier role always receives the mandatory core `verifier-core`
(version `core-1`): Playwright E2E verification of the important user flows,
tests with demonstrable value, change impact and test selection, and root
cause routing. The core belongs to the role, so any agent assigned as Verifier
receives it. It is applied when skills are resolved and again when the prompt
is built. A custom skill with the ID `verifier-core`, an empty skill list, a
replaced list, or another team file cannot remove or override it.

Custom skills are independent. Put a `<id>.md` file in the skills directory
or create the skill on the Skills screen, then name it in the Team screen's
Skills field. Paste a list such as
`state-transition-testing.md, async-behavior-testing.md`. Commas, semicolons,
whitespace, and new lines separate names, the `.md` suffix is removed, and
duplicates are dropped. Names missing from the library are listed under the
field and block saving. Removing a name excludes its content from the next run
and keeps the core and the remaining skills.

A run pins the custom skill versions when it starts. The core is versioned in
code. Each Verifier attempt records the core version label with its skill
snapshot. A workspace or profile that lists only `verify`, or no custom skills,
keeps working and receives the core on its next Verifier attempt.

## Work

Browse sprints from the configured work source, refine items with an agent,
and plan which items to drop.

## Connect

Check each integration and repository, edit domain rules, and preview which
domains a change touches.

## Growth

```mermaid
flowchart LR
    A["Signals from runs"] --> B["Propose a change to a skill, agent, or flow"]
    B --> C["Operator reviews the evidence"]
    C -->|Accept| D["Apply as a new version"]
    C -->|Reject| E["Keep the decision for audit"]
```

## Pool

Set the providers and model tiers that agents may use, and check remaining
quota where a quota command is configured.

## Office 3D

```mermaid
flowchart LR
    A["Read team, overview, and run timelines"] --> B["Map run state to visual states"]
    B --> C["Show agents at desks with Name · Role labels"]
    C --> D["Camera follows gates, handoffs, and active agents"]
    B --> E["List agent status when WebGL 2 is unavailable"]
```

The Office is read-only and nothing depends on it. Each status shows an icon
and text, never colour alone. Camera modes are Cinematic, Follow, and Manual.
When the system asks for reduced motion, the camera stays on the Manual
overview. The renderer loads only when someone opens the Office.

## Settings

```mermaid
flowchart LR
    A["Settings › Project"] --> B["Link or clone repositories"]
    A --> C["Choose offline or online work items"]
    A --> D["Set up GitHub Issues or Jira"]
    B --> E["Save"]
    C --> E
    D --> E
    E --> F["Reload to apply"]
```

The Project tab edits the open project: repositories and their Git status,
the work item source, GitHub Issues and Jira, which repository each work item
uses, and Team Lead guidance. GitHub Issues can create one issue per offline
work item and check that every item has an issue. Saved changes apply after
**Reload to apply** restarts the host with the project.

The Checks tab runs environment checks for tools, the project database, agent
CLIs, and integrations, and shows what to fix.
