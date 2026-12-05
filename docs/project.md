# Project tables

## Features

| Feature | User outcome | Toggle and flow |
| --- | --- | --- |
| Repository checks | Maintainers can review a clean candidate before it leaves their machine. | [Maintainer guide](maintainers.md) |
| Workflow core | Run ordered checks and keep each completed outcome. | [Flow and design](architecture.md) |
| Goal workflow API | Run two synthetic goals and see the checks, outcome, and next step. | [Feature flag and flow](goal-workflow.md) |
| Goal Tracker playground | A new user can select a goal, run checks, and see the next action or reason the run stopped. | [UI and API flow](goal-workflow.md) |

## Tech stack

| Layer | Technology | Reason |
| --- | --- | --- |
| Runtime | .NET SDK | C# build and platform analyzers. |
| Repository | Git, Python 3, Gitleaks | Inspect Git objects and enforce the public file boundary. |
| Code style | Roslyn syntax and ESLint | Reject C#, TypeScript, and React comments. Explain behavior and decisions in docs. |
| Git object format | SHA-256 | Use the existing GitHub history. SourceLink metadata is disabled because the pinned SDK rejects its 64-character revisions. |
| Workflow core | C# with no runtime package references | Run independently of UI, providers, and storage. |
| Workflow API | ASP.NET Core | Return server-side feature availability and structured fixture-only workflow results. |
| Frontend | React, TypeScript, and Vite | Run a same-origin playground with strict client data and feature handling. |
| UI tests | Vitest, jsdom, and Testing Library | Simulate healthy, disabled, stale, and failed requests and inspect rendered outcomes. |
| CI | GitHub Actions, SonarQube Cloud | Run repeatable checks and assess new code. |

## Versions

| Component | Version | Reason |
| --- | --- | --- |
| .NET | SDK 10.0.404; target net10.0 | Matches the source runtime family. Build uses a patch-compatible SDK. |
| Node | 22.23.5 | Supported Node 22 patch for the frontend toolchain. |
| React / React DOM | 19.3.1 | Existing major and matching versions for rendering. |
| React types | 19.3.3 / 19.3.0 | Typed React and DOM APIs for TypeScript. |
| TypeScript | 5.9.3 | Supported by the selected type-aware ESLint plugin. |
| ESLint / TS plugin / Hooks plugin | 10.16.0 / 8.74.0 / 7.1.1 | Enforce type-aware rules, hook correctness, and nesting limits. |
| Vite | 8.4.1 | Retain the source bundler line and pair with the supported Vitest version. |
| Node types | @types/node 22.20.7 | Type-check the Vite server regression test against Node 22. |
| UI unit tests | Vitest and V8 coverage 5.1.2, jsdom 31.0.1, Testing Library React 16.3.3 and DOM 10.4.2 | Run browser-shaped tests and supply LCOV evidence. The chosen versions pass the dependency audit. |
| SonarScanner for .NET | 12.1.0 | Build-integrated C# and TypeScript analysis with a failing quality gate. |
| .NET test tooling | Test SDK 18.0.1, xUnit 2.9.3, VS adapter 3.1.5, Coverlet 10.1.1 | Run portable assertions and send OpenCover evidence to CI. |
| HTTP test host | Microsoft.AspNetCore.Mvc.Testing 10.0.15 | Exercise real endpoints and feature flag behavior. |
| Gitleaks | 8.30.1 | Git history and staged scanning with redacted findings. |

## How to run

| Task | Command |
| --- | --- |
| Select the runtimes | Install the .NET SDK from `global.json` and Node from `.node-version`. With nvm, run `nvm use "$(cat .node-version)"`. |
| Install hooks | `git config core.hooksPath .githooks` |
| Use the commit template | `git config commit.template .gitmessage` |
| Check a staged candidate | `./scripts/check-public staged` |
| Check every committed snapshot | `./scripts/check-public history` |
| Verify source, comments, and build checks | `./scripts/verify` |
| Verify the core workflow | `dotnet test --configuration Release` |
| Start the Goal API | `Features__GoalWorkflow=true dotnet run --project src/Api --no-launch-profile --urls http://127.0.0.1:5080` |
| Run the sample via API | `curl -fsS -X POST http://127.0.0.1:5080/api/goals/reading-corner/run` |
| Install and start the UI in a second terminal | `npm --prefix src/web ci && npm --prefix src/web run dev` |
| Open the playground | [http://127.0.0.1:5173](http://127.0.0.1:5173) |
| Verify the frontend | `npm --prefix src/web run test` |
