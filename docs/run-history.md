# Run history and evidence

After a restart, an operator can open the same timeline and see the stage that
produced each piece of evidence. A pending approval can resume against its
original work item and recorded stage outputs.

```mermaid
flowchart LR
    A["Stage or gate completes"] --> B["Record outcome and attempt identity"]
    B --> C["Save the run atomically"]
    C --> D["Open history or restart"]
    D --> E["Read the same timeline"]
    E -->|Gate still pending| F["Record the operator decision"]
    F --> C
```

| Decision | Value |
| --- | --- |
| Save a run and its timeline in one atomic write | An operator sees consistent state and evidence, even during retries. |
| Keep the sample definition alongside the run | A later fixture edit leaves the pending run reproducible. |
| Write under the configured private data directory | The learner can reopen runs across restarts and keep their local data out of Git. |

`Features__RunHistory` controls the history UI and its API. Both use
`Data__Directory` for storage. The default is the operating system’s local
application-data directory for TokyoWS. Set the variable to the repo’s ignored
`data/` folder to keep the playground state together. A failed disk write
returns a retryable error without publishing a partial write.
Storage moves from JSON snapshots to SQLite, as recorded in the
[architecture decisions](architecture.md).
