# Project tables

## Features

| Feature | User outcome | Toggle and flow |
| --- | --- | --- |
| Repository checks | Maintainers can review a clean candidate before it leaves their machine. | [Maintainer guide](maintainers.md) |
| Workflow core | Run ordered stages, pause for approval, and retain structured stage outcomes. | [Flow and design](architecture.md) |
| Workflow playground API | Start a sample workflow, approve or reject its plan, and fetch its report. | [Feature flag and flow](workflow-playground.md) |
| Team | Review and change assignments for the sample roles. | [Flow and setup](workbench.md#team) |
| Pool | See primary and fallback routing as replay candidates change. | [Flow and setup](workbench.md#pool) |
| Office | Inspect workstation state on a 3D floor and in an accessible list. | [Flow and setup](workbench.md#office) |
| Growth | Create and review an improvement tied to recorded failure evidence. | [Flow and setup](workbench.md#growth) |
| Flow | Inspect ordered stages and activate a new revision for future runs. | [Flow design](workbench.md#flow) |
| Home dashboard | See pending approvals, completed runs, and stops from recent activity. | [Home flow](workbench.md#home) |
| Run history and evidence | Reopen stable run timelines and resume pending work after restart. | [History flow](run-history.md) |
| Local storage | Keep runs, evidence, decisions, and configuration revisions related and durable. | [Storage flow](storage.md) |
| Workflow playground | Review the plan and see each completed stage, a stopped run, or final feedback. | [UI and API flow](workflow-playground.md) |

## Tech stack

| Layer | Technology | Reason |
| --- | --- | --- |
| Runtime | .NET SDK | C# build and platform analyzers. |
| Repository | Git, Python 3, Gitleaks | Inspect Git objects and enforce the public file boundary. |
| Code style | Roslyn syntax and ESLint | Reject C#, TypeScript, and React comments. Explain behavior and decisions in docs. |
| Git object format | SHA-256 | Use the existing GitHub history. SourceLink metadata is disabled because the pinned SDK rejects its 64-character revisions. |
| Workflow core | C# with no runtime package references | Run independently of UI, providers, and storage. |
| Team | C# and React | Local roster versions with revision checks. |
| Pool | C# and React | Versioned candidate availability used by the replay runner. |
| Office | C# and React | Procedural Three.js scene backed by recorded activity. |
| Growth | C# and React | C# proposal decisions and a React review screen. |
| Flow definitions | C# validation and local versions | Pin the active revision when starting a run. |
| Dashboard projection | C# read model and React | Summarize the same stored runs used by the history page. |
| Local storage | SQLite through Microsoft.Data.Sqlite | Relational, durable state for runs, evidence, decisions, and revisions. |
| Workflow API | ASP.NET Core | Expose feature availability and keep approval and evidence together in one atomic write. |
| Frontend | React, TypeScript, and Vite | Run a same-origin work item and timeline UI with server-controlled decisions. |
| UI tests | Vitest, jsdom, and Testing Library | Simulate healthy, disabled, stale, and failed requests and inspect rendered outcomes. |
| CI | GitHub Actions, SonarQube Cloud | Run repeatable checks and assess new code. |

## Versions

| Component | Version | Reason |
| --- | --- | --- |
| Team API | Preview | Assign a primary or backup seat to a sample role. |
| Pool API | Preview | Save availability and select the first able candidate. |
| Office API | Preview | Project recent run states onto sample team stations. |
| Growth API | Preview | Save a proposal by attempt and record a human decision. |
| Flow API | Preview | Read stage order and save feedback changes with an expected revision. |
| Home API | Preview | Group recent runs into actionable states and link to the timeline. |
| Local storage schema | Migration 1, preview | Runs, timelines, decisions, Team, Pool, Flow, and Growth tables. JSON snapshots from earlier previews are not imported. |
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
| Start the local workbench API | `./scripts/start-workbench` |
| Start a sample run | `curl -fsS -X POST http://127.0.0.1:5080/api/playground/samples/status-label/runs` |
| Approve its plan | `curl -fsS -H 'Content-Type: application/json' -d '{"gate":"plan","approved":true}' http://127.0.0.1:5080/api/playground/runs/<run-id>/decision` |
| Disable an individual feature | Set its documented flag, for example `Features__Office=false ./scripts/start-workbench`. |
| Install and start the UI in a second terminal | `npm --prefix src/web ci && npm --prefix src/web run dev` |
| Open the playground | [http://127.0.0.1:5173](http://127.0.0.1:5173) |
| Verify the frontend | `npm --prefix src/web run test` |
