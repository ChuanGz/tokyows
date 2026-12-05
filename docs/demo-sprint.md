# Goal Tracker sprint demo

Demo mode replays a short sprint so you can see how the team works together
without an agent CLI. Every Agent reply and operator action comes from
[`samples/scenarios/goal-tracker-sprint.json`](../samples/scenarios/goal-tracker-sprint.json).
The engine itself is real: it routes failures, rework, questions, gates,
lessons, and Growth signals exactly as it does for live Agents.

All failures in the demo are scripted. GOAL-6 starts from simulated user
feedback that was written for the demo, not collected from real users.

```mermaid
flowchart LR
    A["Start with Workspace__Demo=true"] --> B{"Engine database empty?"}
    B -->|No| C["Keep existing runs and queue the replies for the open run"]
    B -->|Yes| D["Replay six runs with scripted replies and operator actions"]
    D --> E["Draft Growth proposals from the signals"]
    E --> F["Activate one proposal and leave one for review"]
    F --> G["Start GOAL-4 and stop at the design gate"]
    G --> H["You approve or reject it in the run view"]
```

## Runs

| Run | What it shows | Where to look |
| --- | --- | --- |
| GOAL-1 · Show the next milestone | A clean pass. The frontend Agent asks the Architect a question and gets an answer. Diff and test evidence on each stage. | Run → Handoffs, Evidence |
| GOAL-3 · Show progress as a percentage | Analyze stops for a business decision. Implement fails without a diagnosis and asks the Team Lead. Verify finds a broken criterion and sends the work back to Implement. The operator corrects the Team Lead's advice. | Run → Timeline, Team Lead, Work, Lessons |
| GOAL-2 · Keep completed milestones visible | The operator rejects the design at the gate and the Architect revises it. Implement fails with a known cause and retries on its own. A teammate question stays unresolved and raises a conflict. Verify sends the work back to Implement. | Run → Timeline, Handoffs, Lessons |
| GOAL-5 · Decide whether Goal Tracker needs cloud sync | The Analyst asks the Architect before a lasting-impact decision. The operator keeps the app local-only. The item ends after Analyze because nothing needs to be built. | Run → Handoffs, Lessons |
| GOAL-6 · Show nearly finished goals first | Simulated feedback becomes a work item. Verify finds a missing business rule, asks the Analyst instead of guessing, and sends the work back to Analyze. The run passes after the clarified criteria. | Run → Timeline, Team Lead, Handoffs |
| GOAL-7 · Regression check after the sprint | The test-only path: Analyze routes straight to Verify, which rechecks earlier work with evidence. | Run → Work, Evidence |
| GOAL-4 · Summarize the goal list | Analyze and Design apply lessons from earlier runs. The run waits at the design gate for you. After approval, Implement uses the skill version that Growth activated. | Home, Run → Lessons on earlier runs, Growth |

## Learning loop

```mermaid
flowchart LR
    A["Operator decides, rejects a gate with a note, or corrects advice"] --> B["The engine records a lesson in the same transaction"]
    B --> C["Later attempts get the relevant lessons as context"]
    B --> D["The Team Lead sees the lessons when asked for guidance"]
    B --> E["Knowledge lists and searches the lessons"]
    F["Failures, rework, and corrections across runs"] --> G["Growth signals"]
    G --> H["Proposal, evaluation, approval, new version"]
```

After the replay, the Growth view shows three signals:

| Signal | Source in the demo | Demo proposal |
| --- | --- | --- |
| Recurring failure: frontend Agent in Implement | GOAL-3 and GOAL-2 | Skill `implement-react` checks boundary cases. Evaluated, approved, and active. |
| Upstream rework to Implement | Verify findings in GOAL-3 and GOAL-2 | None. Use **Draft a fix** to try the flow yourself. |
| Team Lead correction | GOAL-3 advice feedback | Skill `team-lead` names boundary cases. Evaluated and waiting for your approval. |

## Try it

| Step | Action |
| --- | --- |
| Start | `Workspace__Demo=true ./scripts/start-workbench` with an empty `Data__Directory`, then start the UI. |
| Follow a rework | Open GOAL-3 or GOAL-6 in Runs and read the Timeline from top to bottom. |
| Read the lessons | Open Knowledge, or the Lessons tab of GOAL-3 and GOAL-2. Search Knowledge for `round down`. |
| Decide yourself | Open GOAL-4, approve or reject the design with a note, and watch the remaining stages run. |
| Grow the team | Open Growth, approve and activate the Team Lead proposal, or roll back the active one. |

The demo replays only on an empty engine database. To replay it, point
`Data__Directory` to a new folder. Edit the scenario file to change the story.
Each reply follows the same output schema as a live Agent.
