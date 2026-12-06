# Contributing

Tell us what a person or team is trying to do, where the workflow falls short,
and what evidence would prove an improvement. An accepted issue defines scope.
External developers and AI agents are welcome to implement changes and open PRs,
including from forks. The maintainer reviews every contribution.
Issue submissions carry no promise of a reply or change.

Fork the repository and create a feature or fix branch, then open a PR to `main`.
Only the repository owner and dedicated app may update upstream `agent/*`
branches; use your own fork or another branch name for community work.
Install the [Git hooks and check tools](docs/project.md#how-to-run) before committing.
Use a personal email or a GitHub noreply email for author and committer metadata.
Standard trailers such as `Co-authored-by`, `Signed-off-by`, and `Reviewed-by`
are welcome. Publish only identities and contact details you are willing to make
public. Known private terms and credentials remain blocked in files and metadata.

Use `type(scope): outcome` for commits. Ship one usable change at a time with
tests, setup instructions, and the affected rows in the [project tables](docs/project.md).
Name code after the behavior it owns. Review dependency direction, keep branches
shallow, and keep source code free of comments. Put behavior, decisions, and
important branches in the relevant flow and docs. Record the purpose, selected version, and security and license
checks for each new or changed dependency.

A PR needs green security, quality, and automatic SonarCloud checks plus a score of at least
8/10. Score user value, scope, correctness, test evidence, and maintainability
from 0 to 2 each. Value needs at least 1 point. Review applies to the exact head
commit. Only the maintainer can record this score; a contributor or agent cannot
approve their own PR. A new commit needs a new review and score.
SonarCloud analyzes PRs without a contributor token or per-analysis approval;
its automatic mode has partial C# support and does not import test coverage.
Builds and tests still run in CI. GitHub may require approval to start workflows
from external contributors, independently of SonarCloud analysis.
See the [maintainer guide](docs/maintainers.md) for scoring and repository setup.
