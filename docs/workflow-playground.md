# Agent Workflow Playground

A learner can run a work item, review the agent’s plan, and inspect what each
stage produced. The sample adapter replays recorded outputs so the workflow
runs locally without configuring a model, team, or agent.

```mermaid
flowchart TD
    A["Open the playground or call its API"] --> B{"Playground enabled?"}
    B -->|Off| C["Hide controls and reject direct requests"]
    B -->|On| D["Load a sample work item"]
    D --> E["Analyze the request and draft the plan"]
    E --> F{"Operator decision"}
    F -->|Reject| G["End with the reviewed plan"]
    F -->|Approve| H["Replay implementation and verification outputs"]
    H -->|Verification fails| I["Stop and show the evidence"]
    H -->|Verification passes| J["Show feedback and finish the run"]
```

| Stage | Value to the user |
| --- | --- |
| Analyze | The learner sees the request and the behavior affected by it. |
| Plan | The operator can approve or reject the approach before implementation. |
| Implement | After approval, the run records the sample implementation output. |
| Verify | The report shows which recorded check passed or why the workflow stopped. |
| Feedback | After verification passes, the report offers a next step. |

The server reads `Features__WorkflowPlayground`, with missing or invalid values
treated as off. An already-open page reacts to the server’s current decision on
its next request.

Runs are kept in memory for up to 30 minutes per process and may expire sooner
when the local cache fills. The server records a decision against the pending gate. A matching retry
returns the current report. A conflicting decision or an unknown gate returns
a conflict. Turn the flag off to disable the playground.
Reverting this change requires no data migration.
