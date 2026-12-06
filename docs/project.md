# Project tables

## Features

| Feature | User outcome | Toggle and flow |
| --- | --- | --- |
| Repository checks | Developers and AI agents can contribute from forks; security, quality, automatic SonarCloud analysis, and maintainer scoring protect publication. | [Contribution flow](../CONTRIBUTING.md), [maintainer guide](maintainers.md) |
| Workflow engine | Run work items through flow stages with agents, gates, retries, and evidence. | [Architecture](architecture.md) |
| Agent runtime | Run agent attempts through the CLI found on the machine, inside a sandbox with build and test tools. | [Model defaults](configuration.md#model-defaults) |
| Connectors | Read local or Jira work items, prepare repository workspaces, and notify Webex. | [Settings](configuration.md#settings) |
| Demo mode | Watch a Goal Tracker sprint with questions, decisions, guidance, rework, lessons, and Growth proposals, then decide the last run yourself. | `Workspace__Demo`, [sprint demo](demo-sprint.md) |
| Team lessons | Operator decisions, rejected gates, and corrected advice become lessons that later runs and the Team Lead read. | `Features__Knowledge`, [learning loop](demo-sprint.md#learning-loop) |
| Home | See stages, active agents, and what needs the operator first. | `Features__Home`, [flow](workbench.md#home) |
| Runs | Start runs, follow attempts and evidence, and approve, reject, or answer agents. | `Features__Runs`, [flow](workbench.md#runs) |
| Flow | Edit stages and gates and keep each revision. | `Features__Flow`, [flow](workbench.md#flow) |
| Knowledge | Search workspace knowledge, team lessons, and Team Lead cards. | `Features__Knowledge`, [flow](workbench.md#knowledge) |
| Team | Set each agent’s name, role, provider, model, and effort. | `Features__Team`, [flow](workbench.md#team) |
| Skills | Edit and roll back role instructions. The Verifier always receives a mandatory Playwright E2E core, and operators attach custom skills in Team. | `Features__Skills`, [flow](workbench.md#skills) |
| Work | Browse sprints, refine items, and plan drops. | `Features__Work`, [flow](workbench.md#work) |
| Connect | Check integrations and edit domain rules. | `Features__Connect`, [flow](workbench.md#connect) |
| Growth | Turn run signals into reviewed improvements. | `Features__Growth`, [flow](workbench.md#growth) |
| Pool | Choose providers and tiers and check quota. | `Features__Pool`, [flow](workbench.md#pool) |
| Office 3D | Watch the agent team at their desks, with an accessible status list. | `Features__Office`, [flow](workbench.md#office-3d) |
| Settings | Check tools, folders, agent CLIs, and integrations. | `Features__Settings`, [flow](workbench.md#settings) |
| Workflow playground | Review the plan and see each completed stage, a stopped run, or final feedback. | `Features__WorkflowPlayground`, [UI and API flow](workflow-playground.md) |
| Run history and evidence | Reopen stable playground timelines and resume pending work after restart. | `Features__RunHistory`, [history flow](run-history.md) |
| Local storage | Keep engine and playground state related and durable. | [Storage flow](storage.md) |

## Tech stack

| Layer | Technology | Reason |
| --- | --- | --- |
| Runtime | .NET SDK | C# build and platform analyzers. |
| Repository | Git, Python 3, Gitleaks | Inspect Git objects and enforce the public file boundary. |
| Code style | Roslyn syntax and ESLint | Reject C#, TypeScript, and React comments. Explain behavior and decisions in docs. |
| Git object format | SHA-256 | Use the existing GitHub history. SourceLink metadata is disabled because the pinned SDK rejects its 64-character revisions. |
| Workflow core | C# with no runtime package references | Run the playground independently of UI, providers, and storage. |
| Engine | C# modules with contract, domain, and store folders | Keep each workflow rule with its own schema. Reach the runtime and connectors only through contracts. |
| Agent runtime | C# process adapters for agent CLIs | Use the agent CLI the user already has, with a scripted provider for demo mode. |
| Connectors | C# with HttpClient | Read work items and talk to platforms behind permitted operations. |
| Office | Three.js with CSS2D labels | Read-only scene with labels that stay readable at any zoom. |
| Local storage | SQLite through Microsoft.Data.Sqlite | Relational, durable state for runs, evidence, decisions, and revisions. |
| Workflow API | ASP.NET Core | Expose feature availability and keep approval and evidence together in one atomic write. |
| Frontend | React, TypeScript, and Vite | Run a same-origin work item and timeline UI with server-controlled decisions. |
| UI tests | Vitest, jsdom, and Testing Library | Simulate healthy, disabled, stale, and failed requests and inspect rendered outcomes. |
| Browser E2E | Playwright Test | Drive the Team skills workflow in a real browser. Run with `npm --prefix src/web run e2e` after `npx playwright install chromium`. Not part of `scripts/verify`, which has no browser. |
| CI | GitHub Actions, SonarQube Cloud | Run repeatable checks and assess new code. |

## Versions

| Component | Version | Reason |
| --- | --- | --- |
| Engine and workbench APIs | Preview | Runs, Flow, Team, Pool, Skills, Work, Connect, Growth, Knowledge, Home, and doctor endpoints. |
| Built-in defaults | `builtin-1` | Team, flow, skills, Team Lead notes, and Goal Tracker work items written to a new workspace. |
| Playground storage schema | Migration 1, preview | Runs, timelines, and decisions. Earlier Team, Pool, Flow, and Growth preview tables are not imported. |
| Microsoft.Data.Sqlite | 10.0.15 | Same release line as the ASP.NET Core test host. Resolves SQLitePCLRaw 2.1.13 with the bundled SQLite library. MIT and Apache-2.0 licenses, and SQLite is public domain. The locked restore NuGet audit reports no advisories. |
| Workflow playground API | Preview | Start, read, and decide on a fixture-backed workflow run. |
| Three.js and types | 0.187.0 | Reuse the source renderer for camera and scene geometry. [MIT license](../src/web/public/licenses/three.html). |
| .NET | SDK 10.0.404; target net10.0 | Matches the source runtime family. Build uses a patch-compatible SDK. |
| Node | 22.23.5 | Supported Node 22 patch for the frontend toolchain. |
| React / React DOM | 19.3.1 | Existing major and matching versions for rendering. |
| React types | 19.3.3 / 19.3.0 | Typed React and DOM APIs for TypeScript. |
| TypeScript | 5.9.3 | Supported by the selected type-aware ESLint plugin. |
| ESLint / TS plugin / Hooks plugin | 10.16.0 / 8.74.0 / 7.1.1 | Enforce type-aware rules, hook correctness, and nesting limits. |
| Vite | 8.4.1 | Retain the source bundler line and pair with the supported Vitest version. |
| Node types | @types/node 22.20.7 | Type-check the Vite server regression test against Node 22. |
| Browser E2E | Playwright Test 1.65.2 (Apache-2.0), dev dependency only | Verify browser flows such as Team skills assignment, the same tool the Verifier core requires. Selected as the current release; `npm audit --audit-level=high` reports no advisories; installed with `--ignore-scripts` and the browser is downloaded separately. Its specs mock the engine API and prove UI behavior only, not persistence. |
| UI unit tests | Vitest and V8 coverage 5.1.2, jsdom 31.0.1, Testing Library React 16.3.3 and DOM 10.4.2 | Run browser-shaped tests and supply LCOV evidence. The chosen versions pass the dependency audit. |
| SonarCloud analysis | Automatic Analysis, service managed | Analyze upstream and fork PRs without exposing analysis tokens. C# support is partial and coverage is not imported; CI still builds and tests. The `sonar` job requires a successful result from the SonarCloud app on the exact commit. |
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
| Verify contribution and review gates | `python -m unittest discover -s scripts -p 'test_*.py'` |
| Await automatic SonarCloud analysis | CI runs `./scripts/sonar` with a read-only GitHub token and the exact head ID; no Sonar token or approval is needed. |
| Verify source, comments, and build checks | `./scripts/verify` |
| Verify the core workflow | `dotnet test --configuration Release` |
| Start the local workbench API | `./scripts/start-workbench` |
| Start it with the Goal Tracker sprint demo | `Workspace__Demo=true ./scripts/start-workbench` with an empty `Data__Directory` |
| Start a sample run | `curl -fsS -X POST http://127.0.0.1:5080/api/playground/samples/status-label/runs` |
| Approve its plan | `curl -fsS -H 'Content-Type: application/json' -d '{"gate":"plan","approved":true}' http://127.0.0.1:5080/api/playground/runs/<run-id>/decision` |
| Disable an individual feature | Set its documented flag, for example `Features__Office=false ./scripts/start-workbench`. |
| Install and start the UI in a second terminal | `npm --prefix src/web ci && npm --prefix src/web run dev` |
| Open the workbench | [http://127.0.0.1:5173](http://127.0.0.1:5173) |
| Verify the frontend | `npm --prefix src/web run test` |
