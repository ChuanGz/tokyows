# TokyoWS

TokyoWS is an agent workflow reference shared for learning and reuse under Apache-2.0.
Individuals and teams are welcome to use it, report reproducible problems, and
suggest improvements through [the contribution workflow](CONTRIBUTING.md).
External developers and AI agents can contribute code through fork pull requests,
with maintainer review, quality checks, and security checks required.

The project is provided as is, without a commitment to support, maintenance, or
bug fixes. You are responsible for evaluating and operating your own deployment.
See the [license](LICENSE) for the applicable terms.

The [workbench](docs/workbench.md) is a control room for an agent team: Home,
Runs, Flow, Knowledge, Team, Skills, Work, Connect, Growth, Pool, Office 3D, and
Settings. Agents work through the CLI found on your machine. Demo mode replays a
[Goal Tracker sprint](docs/demo-sprint.md) without any agent CLI: questions
between Agents, operator decisions, Team Lead guidance, rework, lessons, and
Growth proposals.

TokyoWS keeps no project data in its own folder. You create a project with a
key such as `ECOM`, and TokyoWS creates a folder for it next to `tokyows` with
one SQLite database. A project links one or more repositories, reads work
items from Markdown files (offline) or from GitHub Issues or Jira (online), and
agents work directly in your repositories on a `feature/<KEY>` branch.

Start the API and frontend using [How to run](docs/project.md#how-to-run), and
see [configuration](docs/configuration.md) for projects, settings, and feature flags.

See [project tables](docs/project.md), [architecture](docs/architecture.md),
[security reporting](SECURITY.md), and [maintainer setup](docs/maintainers.md).
