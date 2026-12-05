# Workflow samples

Each JSON file contains synthetic work items, the agent outputs recorded for
each stage, and the verification evidence. The Goal Tracker sample includes one
run that completes and one run whose verification fails after plan approval.

`scenarios/goal-tracker-sprint.json` is the workbench demo. It lists each run's
scripted Agent replies, keyed by `role/stage`, and the operator's actions. See
[the sprint demo](../docs/demo-sprint.md).

The API embeds the JSON files in this directory. Keep private files in
`/data/<kind>/` on your machine.
