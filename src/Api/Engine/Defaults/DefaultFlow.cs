namespace TokyoWS.Api.Engine.Defaults;

internal static class DefaultFlow
{
    public const string Json = """
{
  "key": "sdlc",
  "name": "SDLC",
  "description": "M1 default flow: 1 Analyze, 2 Design, 3 Implement, 4 Verify, 5 Feedback, then Done after operator confirmation.",
  "stages": [
    {
      "number": 1,
      "key": "analyze",
      "name": "Analyze",
      "ownerRole": "analyst",
      "outputKind": "Analysis",
      "goal": "Turn the work item into a clear problem statement, scope, constraints, and testable acceptance criteria.",
      "purpose": "Every later stage builds and verifies against these criteria. A wrong or vague criterion causes rework downstream.",
      "expectedOutput": "Who has the problem, evidence that it exists, the outcome that matters, scope and constraints, and acceptance criteria. Raise business decisions now.",
      "needsWorkspace": false,
      "gateAfter": null,
      "reworkTargets": []
    },
    {
      "number": 2,
      "key": "design",
      "name": "Design",
      "ownerRole": "architect",
      "outputKind": "Design",
      "goal": "Choose a solution that meets the acceptance criteria and plan how it will be verified.",
      "purpose": "Engineers implement exactly this design. A shared interface reference keeps backend and frontend work consistent.",
      "expectedOutput": "Proposed solution, affected areas (backend, frontend, or both), a shared interface reference when both are affected, constraints, and the verification approach. Raise lasting-impact decisions now.",
      "needsWorkspace": true,
      "gateAfter": "design-approval",
      "reworkTargets": [ "analyze" ]
    },
    {
      "number": 3,
      "key": "implement",
      "name": "Implement",
      "ownerRole": null,
      "assignments": {
        "backend": "backend-engineer",
        "frontend": "frontend-engineer"
      },
      "outputKind": "Implementation",
      "goal": "Implement the assigned part of the design in the run's working copy.",
      "purpose": "Produce the change that Verify will check against the acceptance criteria.",
      "expectedOutput": "The change in the working copy, a change summary, and anything Verify must know.",
      "needsWorkspace": true,
      "gateAfter": null,
      "reworkTargets": [ "analyze", "design" ]
    },
    {
      "number": 4,
      "key": "verify",
      "name": "Verify",
      "ownerRole": "verifier",
      "outputKind": "Verification",
      "goal": "Check the change against every acceptance criterion and record the evidence.",
      "purpose": "Only verified work reaches review. Each failure must name the criterion and the stage that caused it.",
      "expectedOutput": "One result per acceptance criterion with evidence, and blocking findings with their root stage.",
      "needsWorkspace": true,
      "gateAfter": null,
      "reworkTargets": [ "analyze", "design", "implement" ]
    },
    {
      "number": 5,
      "key": "feedback",
      "name": "Feedback",
      "ownerRole": "reviewer",
      "outputKind": "Review",
      "goal": "Review the change and the verification evidence, and recommend whether the work is ready for completion.",
      "purpose": "The operator confirms completion based on this recommendation.",
      "expectedOutput": "Findings with severity, disposition, and root stage, and a completion recommendation.",
      "needsWorkspace": true,
      "gateAfter": null,
      "reworkTargets": [ "analyze", "design", "implement" ]
    }
  ],
  "limits": {
    "failuresBeforeGuidance": 3,
    "attemptsAfterGuidance": 1,
    "maxReworksPerRun": 4,
    "upstreamAlertThreshold": 2
  }
}
""";
}
