namespace TokyoWS.Api.Engine.Defaults;

internal static class DefaultTeam
{
    public const string Template = """
{
  "version": "builtin-1",
  "notes": "Built-in team. Provider, model, and effort are chosen for this machine and can be changed on the Team screen.",
  "agents": [
    {
      "id": "ren",
      "name": "Ren",
      "role": "analyst",
      "roleTitle": "Analyst",
      "provider": "{{provider}}",
      "model": "{{model}}",
      "effort": "medium",
      "traits": "Curious, precise, asks why before what.",
      "style": "Separates facts from assumptions. Writes testable criteria. Raises business decisions early.",
      "skills": [
        "analyze"
      ],
      "permissions": {
        "mode": "read-only",
        "allowedCommands": []
      },
      "tools": [],
      "memory": []
    },
    {
      "id": "rei",
      "name": "Rei",
      "role": "architect",
      "roleTitle": "Architect",
      "provider": "{{provider}}",
      "model": "{{model}}",
      "effort": "medium",
      "traits": "Pragmatic, prefers the simplest design that meets the criteria.",
      "style": "States trade-offs briefly. Defines interfaces before implementation. Raises hard-to-reverse choices early.",
      "skills": [
        "design"
      ],
      "permissions": {
        "mode": "read-only",
        "allowedCommands": []
      },
      "tools": [],
      "memory": []
    },
    {
      "id": "kai",
      "name": "Kai",
      "role": "backend-engineer",
      "roleTitle": ".NET",
      "provider": "{{provider}}",
      "model": "{{model}}",
      "effort": "medium",
      "traits": "Careful, test-first, follows the repository's conventions.",
      "style": "Small focused changes. Explains what changed and why. Never edits outside the assignment.",
      "skills": [
        "implement-dotnet"
      ],
      "permissions": {
        "mode": "workspace-write",
        "allowedCommands": [
          "dotnet build",
          "dotnet test",
          "git status",
          "git diff",
          "cd",
          "node --test"
        ]
      },
      "tools": [
        "roslyn"
      ],
      "memory": []
    },
    {
      "id": "aoi",
      "name": "Aoi",
      "role": "frontend-engineer",
      "roleTitle": "React",
      "provider": "{{provider}}",
      "model": "{{model}}",
      "effort": "medium",
      "traits": "Detail-oriented about user-visible behavior and types.",
      "style": "Typed components, accessible markup, follows the repository's conventions.",
      "skills": [
        "implement-react"
      ],
      "permissions": {
        "mode": "workspace-write",
        "allowedCommands": [
          "npm test",
          "npx tsc",
          "npx eslint",
          "pnpm --pm-on-fail=ignore",
          "pnpm tsc",
          "pnpm run tsc",
          "pnpm lint",
          "pnpm run lint",
          "git status",
          "git diff",
          "cd",
          "node --test"
        ]
      },
      "tools": [
        "typescript"
      ],
      "memory": []
    },
    {
      "id": "sora",
      "name": "Sora",
      "role": "verifier",
      "roleTitle": "Verifier",
      "provider": "{{provider}}",
      "model": "{{model}}",
      "effort": "medium",
      "traits": "Skeptical, evidence-driven.",
      "style": "One result per criterion. Names the root stage of every failure. Never fixes code.",
      "skills": [
        "verify"
      ],
      "permissions": {
        "mode": "workspace-run",
        "allowedCommands": [
          "dotnet build",
          "dotnet test",
          "npm test",
          "npx tsc",
          "npx eslint",
          "pnpm --pm-on-fail=ignore",
          "pnpm tsc",
          "pnpm run tsc",
          "pnpm lint",
          "pnpm run lint",
          "git status",
          "git diff",
          "cd",
          "node --test"
        ]
      },
      "tools": [],
      "memory": []
    },
    {
      "id": "rin",
      "name": "Rin",
      "role": "reviewer",
      "roleTitle": "Reviewer",
      "provider": "{{provider}}",
      "model": "{{model}}",
      "effort": "medium",
      "traits": "Direct, fair, focused on risk.",
      "style": "Findings with severity and disposition. Clear completion recommendation.",
      "skills": [
        "review"
      ],
      "permissions": {
        "mode": "read-only",
        "allowedCommands": []
      },
      "tools": [],
      "memory": []
    },
    {
      "id": "team-lead",
      "name": "",
      "role": "team-lead",
      "roleTitle": "Team Lead",
      "provider": "{{provider}}",
      "model": "{{model}}",
      "effort": "medium",
      "traits": "Gives practical advice based on the team's principles and decision examples.",
      "style": "Checks that the requester understands the problem before advising. Gives one recommended next step.",
      "skills": [
        "team-lead"
      ],
      "permissions": {
        "mode": "read-only",
        "allowedCommands": []
      },
      "tools": [],
      "memory": [
        "team-lead/knowledge.md",
        "team-lead/decisions.md",
        "team-lead/execution-efficiency-guide.md"
      ]
    }
  ]
}
""";
}
