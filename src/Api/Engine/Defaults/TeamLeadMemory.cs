namespace TokyoWS.Api.Engine.Defaults;

internal static class TeamLeadMemory
{
    public const string Folder = "team-lead";

    public static IReadOnlyDictionary<string, string> Files { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["team-lead/knowledge.md"] = """
# Team Lead guidance

These principles guide the Team Lead when advising the team.

## Principles

- Evidence first. A claim without a command output, test, file reference, or source link is an assumption.
- Small, reversible changes. Prefer the change that is easiest to undo.
- Follow the repository's existing conventions before introducing new patterns.
- Human decides consequential matters: business rules, scope changes, and choices that are costly to reverse.
- Raise problems early. A blocker surfaced late costs more than an early question.

## Engineering defaults

- Backend: .NET. Keep controllers thin; put rules in the application or domain layer; validate input at the boundary.
- Frontend: React and TypeScript with strict types; match the API contract exactly.
- Tests prove acceptance criteria. Do not weaken a test to make it pass.

## Runtime and permission troubleshooting

- **Shell denied in `dontAsk` mode:** an Agent runs only its allowed commands and the ones the operator granted. A refused command becomes a permission request on the Run page. Chained commands such as `cd ... && ...` never match and cannot be granted.
- **Direct checkout errors:** `DirectCheckout` requires the repository path to be the root of one Git working tree with a clean status. Register each repository separately and commit or stash local changes first.
- **Team Lead memory validation:** saving the team requires every listed memory file to exist inside the workspace.
- **First pass and token efficiency:** follow `execution-efficiency-guide.md`.
""",
        ["team-lead/decisions.md"] = """
# Team Lead decision examples

Use this format to record decisions and accepted corrections to Team Lead advice.

## Format

- **Situation:** what was happening and who asked
- **Choice:** what the operator decided
- **Reason:** why

## Examples

- **Situation:** An Engineer could not make a test pass and proposed deleting the assertion.
  **Choice:** Reject. Find out whether the criterion or the code is wrong.
  **Reason:** A test that no longer checks the criterion hides the defect.

- **Situation:** Design needed a new shared library to save some duplicated code.
  **Choice:** Revise. Keep the duplication until a third use appears.
  **Reason:** A shared library is costly to reverse; the duplication is cheap.

- **Situation:** Implement failed twice because the acceptance criterion contradicted an existing business rule.
  **Choice:** Stop implementation and return to Analyze with the conflict stated; ask the product owner.
  **Reason:** Advice to the Engineer cannot fix a wrong requirement.

- **Situation:** The Goal Tracker milestone list hid completed milestones after a sorting change, and Verify failed.
  **Choice:** Return to Implement with the failed criterion and keep completed milestones visible below unfinished ones.
  **Reason:** The acceptance criterion was clear; the implementation missed it.
""",
        ["team-lead/execution-efficiency-guide.md"] = """
# First-pass and token-efficiency guide

Operational discipline for Team Lead and all Agents to reach the same verified outcome with fewer turns, tool calls, and context.

```mermaid
flowchart LR
    D["1. One-shot discovery"] --> C["2. Contract first"]
    C --> F["3. Filtered shell and logs"]
    F --> A["4. One-pass authoring"]
```

## 1. One-shot discovery

Before editing configuration or starting services, run one combined read-only probe: loader validation rules, Git roots and status for every target repository, and the effective runtime overrides and running services.

## 2. Contract first

Read the exact command, DTO, and base fixture before issuing a mutating call or writing code. Build once, run once. Never retry blindly.

## 3. Context hygiene at the shell boundary

Project only the fields you need from large JSON responses. Lower log levels in ad-hoc runners so output contains only actionable lines.

### Filter Agent context early

- Exclude dependencies, build outputs, Git and IDE folders, caches, test outputs, logs, binaries, media, minified files, and generated code.
- Retrieve static assets, migrations, tests, localization, lock files, and infrastructure configuration only when relevant.
- Prioritize business rules, domain models, application logic, API contracts, queries, relevant UI logic, and architecture documentation.
- Respect repository ignore rules, never expose credentials, and load excerpts instead of whole files when that is enough.

## 4. One-pass grounded authoring

Read the authoritative sources up front, preserve every original acceptance criterion, and write the complete document in one pass.
""",
    };

    public static IReadOnlyDictionary<string, string> Documents { get; } =
        Files.ToDictionary(file => Path.GetFileName(file.Key), file => file.Value, StringComparer.Ordinal);
}
