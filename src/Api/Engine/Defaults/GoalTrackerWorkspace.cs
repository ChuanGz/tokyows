namespace TokyoWS.Api.Engine.Defaults;

internal static class GoalTrackerWorkspace
{
    public const string RepositoryKey = "goal-tracker";

    public static IReadOnlyDictionary<string, string> WorkItems { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["GOAL-1"] = """
# GOAL-1 — Show the next milestone

**Type:** Story
**Status:** To Do
**Assignee:** Unassigned

Teammates open the goal list and cannot tell where to start.

## Request

- Show the first unfinished milestone on each goal.
- A goal whose milestones are all complete says that every milestone is complete.

## Where

Repository `goal-tracker`, `src/goals.ts`.
""",
        ["GOAL-2"] = """
# GOAL-2 — Keep completed milestones visible

**Type:** Story
**Status:** To Do
**Assignee:** Unassigned

Make unfinished milestones easier to spot while keeping completed work visible.

## Request

- List unfinished milestones first.
- Completed milestones stay visible below them.

**Blocked by:** GOAL-1

## Where

Repository `goal-tracker`, `src/goals.ts`.
""",
        ["GOAL-3"] = """
# GOAL-3 — Show progress as a percentage

**Type:** Story
**Status:** To Do
**Assignee:** Unassigned

Show how far each goal has progressed.

## Request

- Show the share of completed milestones as a whole-number percentage.
- A goal without milestones shows "No milestones yet" instead of a percentage.

## Where

Repository `goal-tracker`, `src/goals.ts`.
""",
        ["GOAL-4"] = """
# GOAL-4 — Summarize the goal list

**Type:** Story
**Status:** To Do
**Assignee:** Unassigned

Teammates want to see at a glance how many goals are complete.

## Request

- Show "<done> of <total> goals complete" above the list.
- A goal counts as complete only when every milestone is done.
- An empty list shows "No goals yet".

## Where

Repository `goal-tracker`, `src/goals.ts`.
""",
        ["GOAL-5"] = """
# GOAL-5 — Decide whether Goal Tracker needs cloud sync

**Type:** Decision
**Status:** To Do
**Assignee:** Unassigned

A teammate asked whether goals should sync across devices and need a login.

## Request

- Decide whether Goal Tracker stays a local web app or adds accounts and cloud sync.
- Record the scope so later work items follow it.
""",
        ["GOAL-6"] = """
# GOAL-6 — Show nearly finished goals first

**Type:** Story
**Status:** To Do
**Assignee:** Unassigned

**Simulated feedback** (written for the demo, not collected from real users):
"I lose track of goals that are almost done."

## Request

- Order goals so the ones closest to completion are easy to find.

## Where

Repository `goal-tracker`, `src/goals.ts`.
""",
        ["GOAL-7"] = """
# GOAL-7 — Regression check after the sprint

**Type:** Task
**Status:** To Do
**Assignee:** Unassigned

GOAL-2 and GOAL-6 changed `src/goals.ts`. Recheck that the GOAL-1 and GOAL-3 labels still behave as agreed.

## Where

Repository `goal-tracker`, `src/goals.ts`.
""",
    };

    public static IReadOnlyDictionary<string, string> RepositoryFiles { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["README.md"] = """
# Goal Tracker

A small sample used by the TokyoWS workflow. Goals contain ordered milestones.
""",
        ["src/goals.ts"] = """
export interface Milestone {
  title: string;
  done: boolean;
}

export interface Goal {
  title: string;
  milestones: Milestone[];
}

export function describe(goal: Goal): string {
  return goal.title;
}
""",
    };
}
