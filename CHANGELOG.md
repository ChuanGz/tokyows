# Changelog

All notable changes to TokyoWS are listed here, newest first. TokyoWS has no
tagged releases yet, so entries are grouped by the day they landed on the
development branch.

## Unreleased: 2026-12-06

### Added

- **Project settings.** A project has a key (for example `ECOM`) and a name, and
  lives in its own folder next to `tokyows` holding `project.db`, `repos/`, and
  `work-items/`. TokyoWS keeps only a registry in `data/projects.json`, opens one
  project at a time, and restarts the host in process when the project or its
  settings change.
  - The Projects page creates, opens, and switches projects.
  - Settings > Project edits the saved settings, links or clones repositories,
    chooses the work item source (offline Markdown, GitHub Issues, or Jira),
    connects integrations, and edits Team Lead guidance, all through
    `/api/project`.
  - Start run offers GitHub as a source and a repository choice.
- **GitHub Issues connector.** Signs in with `gh` or a named token variable, maps
  issues to work items, and creates one issue per offline work item titled
  `<KEY>: <title>`. A second sync links existing issues and creates no
  duplicates.
- **Repository per work item.** With several repositories, an agent reads them
  and picks one for each work item. The choice, who made it, and why are saved in
  `work_item_repositories` and reused by later runs.
- **Runs in the linked repository.** A run switches the repository to
  `feature/<KEY>` (created from the default branch when missing) instead of
  cloning it into TokyoWS data, and commits all changes on that branch when the
  run reaches Done.
- **Stage reports in the database.** Analysis and design reports are stored as
  Markdown rows in `stage_reports` instead of files under a reports folder.
- **Contribution guide.** `CONTRIBUTING.md` collects every contribution rule in
  one place.

### Changed

- The team, skills, and Team Lead guidance are read from the project database
  instead of `team.json`, `skills/*.md`, and `config/team-lead`.
- The flow and domain rules are passed to the engine as JSON from the project
  database, and the doctor checks the project database instead of a flow file.
- Documentation (`README.md`, architecture, configuration, storage, workbench,
  project, and the demo sprint) describes projects and the project database.

### Removed

- The Workflow Playground and the Run history mockup, with their API, feature
  flags, pages, and documents.

### Repository and CI

- Review gates recognize published skill core merges, check commit metadata only
  for unpublished commits, and receive the published baseline in the history
  check.

## 2026-12-05

### Added

- **Core and workflow.** The core design and implementation, and the first
  supported agent workflow with gates, rework, and a verified flow.
- **Goal Tracker demo.** A UI demo, plus a replayable sprint with questions
  between Agents, operator decisions, Team Lead guidance, rework, lessons, and
  Growth proposals that runs without any agent CLI (documented in
  `docs/demo-sprint.md`).
- **Workbench control room.** Home with pending and recent workflow runs, Runs,
  Flow, Knowledge, Team, Skills, Work, Connect, Growth, Pool, and Settings, with
  the flow shown as a clear track and rework on demand.
- **Office 3D.** A 3D floor showing workflow activity, with scene rotation and
  disposal covered by tests.
- **Run history.** Run timelines and evidence are kept for every run.
- **Flow inspection.** Workflow options are inspected and versioned.
- **Team.** Versioned sample role assignments.
- **Pool.** New replays are routed through the available candidates.
- **Growth.** Proposals are reviewed with links to the run evidence.
- **Storage.** Workbench state lives in related SQLite tables, selected in
  `docs/storage.md`.
- **Engine.** The workflow engine, runtime, and connectors were ported into the
  repository, and the control room and Office 3D views were brought back in the
  web app.
- **Team lessons.** Lessons are recorded from operator decisions and shown in
  Knowledge and on each run.
- **Skills.** A mandatory Verifier core and custom skill assignment, and shared
  cores loaded for every role: communication for all roles, analysis and
  architecture for Ren and Rei, and implementation and review for Kai, Aoi, and
  Rin.

### Fixed

- The agent workflow demo is restored with its gates.
- The gate label receives the stage index explicitly.

### Repository and CI

- Public repository established with gates: an allowlist of public files, commit
  metadata checks, and verified agent identity.
- Source scanning, Python coverage import, and Sonar reliability and security
  fixes.
- Git hooks use the installed Python on Windows and run Git from its resolved
  absolute path.
- Review gates allow owner contributions and recognize the published workbench,
  full migration, sprint scenario, and skill core merges.
- Tests cover the prioritized workbench user paths, the engine client and feature
  pages, and Team skills assignment with Playwright.
