# Architecture

The workflow core owns step order and outcomes. Callers supply checks and
decide how to show a report. Core has no project or package dependencies.

```mermaid
flowchart LR
    A["Caller provides ordered checks"] --> B["Core validates the definition"]
    B -->|Empty or duplicate key| C["Reject before running work"]
    B -->|Valid| D["Run and record the next check"]
    D -->|Pass and steps remain| D
    D -->|Failure| E["Return the reason and completed checks"]
    D -->|Last check passes| F["Return a passing report"]
```

| Decision | Reason |
| --- | --- |
| Validate the definition before use and snapshot its steps. | A caller can correct an invalid plan before any check runs. Later edits cannot change a run's order. |
| Stop at the first failed check and preserve completed outcomes. | A user sees the immediate problem without misleading results from steps that could not run. |
| Keep reports as structured values. | UI and tests can use the same evidence without parsing display text. |
