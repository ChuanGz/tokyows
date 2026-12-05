# TokyoWS workbench

Use the workbench to inspect workflow state and make decisions using the
recorded evidence. Each view has a server-side feature flag that also controls
whether the UI offers the view.

## Home

```mermaid
flowchart LR
    A["Open Home"] --> B{"Home enabled?"}
    B -->|On| C["Read recent persisted runs"]
    C --> D["Count waiting, completed, and stopped runs"]
    D --> E["Open the selected timeline"]
    B -->|Off| F["Hide the page and reject its API"]
```

The first screen helps an operator find approvals and stopped work. Counts use
the latest 50 runs. The dashboard shows 12 entries and links to History when
`Features__RunHistory` is enabled. Use `Features__Home` to enable the dashboard.

## Flow

```mermaid
flowchart LR
    A["Inspect stages and the plan gate"] --> B["Choose whether to include feedback"]
    B --> C{"Revision is current?"}
    C -->|Yes| D["Save the version for new runs"]
    C -->|No| E["Refresh and review the new version"]
    D --> F["Existing runs use their saved flow"]
```

An operator can review stage order and the mandatory plan gate. The first
editor supports changing the optional feedback stage. Approval stays before
implementation. Use `Features__Flow` to enable this view and its API.

## Team

```mermaid
flowchart LR
    A["Inspect each workflow role"] --> B["Choose its primary or backup seat"]
    B --> C{"Roster revision is current?"}
    C -->|Yes| D["Save the sample assignment"]
    C -->|No| E["Refresh and review"]
```

An operator keeps the roles covered and sees which sample seat is primary.
Assignments live in the private data directory. Enable the roster using
`Features__Team`.

## Pool

```mermaid
flowchart LR
    A["Set candidate availability"] --> B["Start a new workflow"]
    B --> C{"First available replay candidate?"}
    C -->|Found| D["Pin the route and record it in history"]
    C -->|None| E["Show a retryable unavailable state"]
```

An operator can take the primary replay candidate offline and see new runs
route to the backup. This preview uses local replay candidates. Enable it with
`Features__Pool`.

## Office 3D

```mermaid
flowchart LR
    A["Read sample team and recent runs"] --> B["Map approval, stopped, and completed states to stations"]
    B --> C["Inspect a workstation and rotate the camera"]
    B --> D["Read the workstation list if 3D is unavailable"]
```

A learner can see where work is waiting and which station last handled it.
The office is read-only and uses original procedural geometry. Refresh the
view after changing an assignment or completing a run. Enable it with
`Features__Office`. The workstation list remains available without WebGL 2. The renderer and
geometry load on demand when someone opens Office.

## Growth

```mermaid
flowchart LR
    A["Open evidence from a stopped run"] --> B["Propose a change linked to its attempt"]
    B --> C["Operator reviews the proposal"]
    C -->|Accept| D["Keep the approval and evidence for follow-up"]
    C -->|Reject| E["Keep the rejection and evidence for audit"]
```

Use a specific verification failure to explain what should change. A proposal
keeps the evidence and the operator’s decision. Approval records intent for a
future trial. Enable this view with `Features__Growth`.
