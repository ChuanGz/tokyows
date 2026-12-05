# TokyoWS workbench

The workbench is the control room for an agent team. Each view has a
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

The run page shows stage progress, attempts with their exchanges, evidence,
stage reports, model usage, and Team Lead guidance. Control actions carry the
run revision, so a stale page cannot overwrite a newer decision.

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

Runs environment checks for tools, folders, agent CLIs, and integrations, and
shows what to fix.
