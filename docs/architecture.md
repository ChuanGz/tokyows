# Architecture

TokyoWS runs ordered stages and keeps the report for each completed stage.
The playground is one caller of that workflow core.

```mermaid
flowchart LR
    A["React playground"] --> B["Workflow API"]
    B --> C["Workflow core"]
    B --> D["Sample adapter"]
    D --> E["Embedded fixtures"]
```

| Decision | Reason |
| --- | --- |
| Validate step order before a run and snapshot the definition. | Reject definitions that implement before an operator gate. An active run keeps its own order. |
| Pause at the plan and resume after the server records approval. | The operator can inspect the plan before implementation and see its recorded outcome afterwards. |
| Stop at the first failed check and preserve completed outcomes. | Learners can identify the failure without seeing outputs from stages that did not run. |
| Keep reports as structured values. | The UI and tests can inspect the same evidence without parsing display text. |
| Store workbench state in SQLite with per-module schemas, foreign keys, and versioned migrations. | Runs, attempts, evidence, decisions, and versions keep explicit relations. One transaction keeps a state change and its evidence consistent across restarts. |
| Put the work items and recorded results in fixtures. | Adding a sample scenario requires data. The workflow core stays independent of the business example. |
