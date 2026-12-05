# Goal Tracker workflow

A first-time user runs a sample goal check and sees what is ready, what stopped,
and what to do next. The starter goal has completed milestones. A second goal
shows how a check can stop early and explain where to start.

```mermaid
flowchart TD
    A["Open Goal Tracker or call the API"] --> B{"Goal workflow enabled on the server?"}
    B -->|Off| C["Show unavailable and reject direct run requests"]
    B -->|On| D["Pick a sample and run checks"]
    D --> E{"Known sample?"}
    E -->|No| F["Return not found"]
    E -->|Yes| G["Check plan, check progress, find next step"]
    G -->|A check fails| H["Show the reason and stop"]
    G -->|All pass| I["Show completed checks and the next milestone"]
```

| Step | Value to the user |
| --- | --- |
| Open | Check availability before offering an action. An old page still receives the server's current decision. |
| Check the plan | A learner sees whether the example has enough milestones to review. |
| Check progress | A learner sees whether a milestone is complete and what to do if progress has yet to start. |
| Find the next step | A learner leaves with one actionable milestone or confirmation that all are complete. |

The server reads `Features__GoalWorkflow`, with missing or invalid values
treated as off. Use the documented run command to enable the demo. The API
handles only bundled sample IDs and returns structured results in memory.
The UI reads availability before fetching the goals. If the server disables the
feature while the page is open, the next run hides the control and shows the
unavailable state. Retry availability from that screen.

Vite forwards the `/api/` route to the backend. The dev-server regression test
checks that the frontend module `api.ts` still loads locally.

Turn the flag off to disable the feature. There is no persisted demo state
to migrate on rollback.
