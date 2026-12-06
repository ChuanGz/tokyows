namespace TokyoWS.Runtime.Modules.Prompts.Domain;

internal static class OutputSchemas
{
    public const string Attempt = """
    {
      "type": "object",
      "additionalProperties": false,
      "required": ["status", "summary", "output", "handoff", "criteria", "affectedAreas", "interfaceReference", "criterionResults", "findings", "readyForCompletion", "decision", "trace", "diagnosis", "requestType", "unresolvedQuestion", "proposal", "questions", "evidence", "recommendedPath", "routeReason", "permissionRequests", "plannedFiles"],
      "properties": {
        "status": { "type": "string", "enum": ["completed", "failed", "needs_decision"] },
        "summary": { "type": "string" },
        "output": { "type": "string" },
        "handoff": {
          "type": ["object", "null"],
          "additionalProperties": false,
          "required": ["goal", "context", "expectedOutput", "openQuestions"],
          "properties": {
            "goal": { "type": "string" },
            "context": { "type": "string" },
            "expectedOutput": { "type": "string" },
            "openQuestions": { "type": "array", "items": { "type": "string" } }
          }
        },
        "criteria": { "type": "array", "items": { "type": "string" } },
        "affectedAreas": { "type": "array", "items": { "type": "string", "enum": ["backend", "frontend"] } },
        "interfaceReference": { "type": ["string", "null"] },
        "criterionResults": {
          "type": "array",
          "items": {
            "type": "object",
            "additionalProperties": false,
            "required": ["criterion", "passed", "evidence"],
            "properties": {
              "criterion": { "type": "string" },
              "passed": { "type": "boolean" },
              "evidence": { "type": "string" }
            }
          }
        },
        "findings": {
          "type": "array",
          "items": {
            "type": "object",
            "additionalProperties": false,
            "required": ["text", "severity", "blocking", "rootStage", "criterion"],
            "properties": {
              "text": { "type": "string" },
              "severity": { "type": "string", "enum": ["critical", "major", "minor"] },
              "blocking": { "type": "boolean" },
              "rootStage": { "type": ["string", "null"] },
              "criterion": { "type": ["string", "null"] }
            }
          }
        },
        "readyForCompletion": { "type": ["boolean", "null"] },
        "decision": {
          "type": ["object", "null"],
          "additionalProperties": false,
          "required": ["kind", "question", "recommendation", "reason", "consequence", "options"],
          "properties": {
            "kind": { "type": "string", "enum": ["business", "lasting_impact"] },
            "question": { "type": "string" },
            "recommendation": { "type": "string" },
            "reason": { "type": "string" },
            "consequence": { "type": "string" },
            "options": { "type": "array", "items": { "type": "string" } }
          }
        },
        "trace": {
          "type": "array",
          "items": {
            "type": "object",
            "additionalProperties": false,
            "required": ["step", "approach", "blocker", "diagnosis", "evidence"],
            "properties": {
              "step": { "type": "string" },
              "approach": { "type": "string" },
              "blocker": { "type": ["string", "null"] },
              "diagnosis": { "type": ["string", "null"] },
              "evidence": { "type": ["string", "null"] }
            }
          }
        },
        "diagnosis": {
          "type": ["object", "null"],
          "additionalProperties": false,
          "required": ["known", "cause", "rootStage", "confident", "unsure"],
          "properties": {
            "known": { "type": "boolean" },
            "cause": { "type": ["string", "null"] },
            "rootStage": { "type": ["string", "null"] },
            "confident": { "type": ["string", "null"] },
            "unsure": { "type": ["string", "null"] }
          }
        },
        "requestType": { "type": ["string", "null"], "enum": ["ideas", "proposal_decision", null] },
        "unresolvedQuestion": { "type": ["string", "null"] },
        "proposal": { "type": ["string", "null"] },
        "questions": {
          "type": "array",
          "items": {
            "type": "object",
            "additionalProperties": false,
            "required": ["toRole", "question"],
            "properties": {
              "toRole": { "type": "string" },
              "question": { "type": "string" }
            }
          }
        },
        "evidence": {
          "type": "array",
          "items": {
            "type": "object",
            "additionalProperties": false,
            "required": ["kind", "title", "content"],
            "properties": {
              "kind": { "type": "string" },
              "title": { "type": "string" },
              "content": { "type": "string" }
            }
          }
        },
        "recommendedPath": { "type": ["string", "null"], "enum": ["standard", "early_exit", "test_only", "blocked_early", null] },
        "routeReason": { "type": ["string", "null"] },
        "plannedFiles": { "type": "array", "items": { "type": "string" } },
        "permissionRequests": {
          "type": "array",
          "items": {
            "type": "object",
            "additionalProperties": false,
            "required": ["kind", "value", "reason"],
            "properties": {
              "kind": { "type": "string", "enum": ["command", "directory"] },
              "value": { "type": "string" },
              "reason": { "type": "string" }
            }
          }
        }
      }
    }
    """;

    public const string Answer = """
    {
      "type": "object",
      "additionalProperties": false,
      "required": ["answer", "resolved", "blocker"],
      "properties": {
        "answer": { "type": "string" },
        "resolved": { "type": "boolean" },
        "blocker": { "type": ["string", "null"] }
      }
    }
    """;

    public const string Guidance = """
    {
      "type": "object",
      "additionalProperties": false,
      "required": ["understandingCheck", "options", "verdict", "recommendedNextStep", "rationale"],
      "properties": {
        "understandingCheck": { "type": "string" },
        "options": {
          "type": "array",
          "items": {
            "type": "object",
            "additionalProperties": false,
            "required": ["rank", "option", "rationale"],
            "properties": {
              "rank": { "type": "integer" },
              "option": { "type": "string" },
              "rationale": { "type": "string" }
            }
          }
        },
        "verdict": { "type": ["string", "null"], "enum": ["approve", "revise", "reject", null] },
        "recommendedNextStep": { "type": "string" },
        "rationale": { "type": "string" }
      }
    }
    """;

    public const string Refinement = """
    {
      "type": "object",
      "additionalProperties": false,
      "required": ["verdict", "summary", "findings", "questionsForPo", "suggestedCriteria"],
      "properties": {
        "verdict": { "type": "string", "enum": ["ready", "needs-work", "not-ready"] },
        "summary": { "type": "string" },
        "findings": {
          "type": "array",
          "items": {
            "type": "object",
            "additionalProperties": false,
            "required": ["category", "severity", "text"],
            "properties": {
              "category": { "type": "string", "enum": ["clarity", "acceptance-criteria", "edge-case", "dependency", "risk", "conflict", "missing-info"] },
              "severity": { "type": "string", "enum": ["low", "medium", "high"] },
              "text": { "type": "string" }
            }
          }
        },
        "questionsForPo": { "type": "array", "items": { "type": "string" } },
        "suggestedCriteria": { "type": "array", "items": { "type": "string" } }
      }
    }
    """;

    public const string Evaluation = """
    {
      "type": "object",
      "additionalProperties": false,
      "required": ["verdict", "beforeScores", "afterScores", "rationale", "risks"],
      "properties": {
        "verdict": { "type": "string", "enum": ["better", "same", "worse"] },
        "beforeScores": { "type": "array", "items": { "type": "integer", "minimum": 1, "maximum": 5 } },
        "afterScores": { "type": "array", "items": { "type": "integer", "minimum": 1, "maximum": 5 } },
        "rationale": { "type": "string" },
        "risks": { "type": "array", "items": { "type": "string" } }
      }
    }
    """;
}
