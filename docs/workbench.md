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
