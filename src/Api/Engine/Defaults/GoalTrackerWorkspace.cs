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

    public static IReadOnlyDictionary<string, string> DemoReplies { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["analyst/analyze"] = """
{
  "status": "completed",
  "summary": "Agreed which milestone to show and what a completed goal says.",
  "output": "Show the first unfinished milestone in list order. When every milestone is done, show 'Every milestone is complete'.",
  "criteria": [
    "A partly finished goal shows its first unfinished milestone",
    "A completed goal shows 'Every milestone is complete'"
  ],
  "handoff": {
    "goal": "Design the next-milestone label.",
    "context": "Milestones are ordered. Order decides which milestone is next.",
    "expectedOutput": "The function to change and examples for both cases."
  }
}
""",
        ["architect/design"] = """
{
  "status": "completed",
  "summary": "Extend describe() with the next unfinished milestone or the completion message.",
  "output": "describe(goal) returns '<title> · Next: <milestone>' or '<title> · Every milestone is complete'.",
  "affectedAreas": ["frontend"],
  "handoff": {
    "goal": "Implement the label in src/goals.ts.",
    "context": "A goal with milestones [done, open] shows the open one.",
    "expectedOutput": "describe() covers both cases."
  }
}
""",
        ["frontend-engineer/implement"] = """
{
  "status": "completed",
  "summary": "Recorded the expected labels for the scripted example.",
  "output": "describe() now returns the next unfinished milestone or the completion message.",
  "handoff": {
    "goal": "Verify both labels against the criteria.",
    "context": "Check a partly finished goal and a completed goal.",
    "expectedOutput": "One result for each criterion."
  }
}
""",
        ["verifier/verify"] = """
{
  "status": "completed",
  "summary": "Both scripted examples satisfy the acceptance criteria.",
  "output": "The recorded examples cover a partly finished goal and a completed goal.",
  "criterionResults": [
    { "criterion": "A partly finished goal shows its first unfinished milestone", "passed": true, "evidence": "'Launch · Next: Write the guide' for milestones [done, open]." },
    { "criterion": "A completed goal shows 'Every milestone is complete'", "passed": true, "evidence": "'Launch · Every milestone is complete' for milestones [done, done]." }
  ],
  "handoff": {
    "goal": "Review the example and recommend completion.",
    "context": "Both criteria have matching example outcomes.",
    "expectedOutput": "Completion recommendation."
  }
}
""",
        ["reviewer/feedback"] = """
{
  "status": "completed",
  "summary": "The next-milestone label is ready for completion.",
  "output": "Teammates can see where to start on each goal. This is a scripted workflow example.",
  "readyForCompletion": true
}
""",
    };
}
