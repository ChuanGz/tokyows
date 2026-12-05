# Contributing

Tell us what a person or team is trying to do, where the workflow falls short,
and what evidence would prove an improvement. An accepted issue defines scope.
An authorized agent implements and opens the PR. The maintainer reviews it.
Issue submissions carry no promise of a reply or change.

Use `type(scope): outcome` for commits. Ship one usable change at a time with
tests, setup instructions, and the affected rows in the [project tables](docs/project.md).
Name code after the behavior it owns. Review dependency direction, keep branches
shallow, and keep source code free of comments. Put behavior, decisions, and
important branches in the relevant flow and docs. Record the purpose, selected version, and security and license
checks for each new or changed dependency.

A PR needs green security, quality, and Sonar checks plus a score of at least
8/10. Score user value, scope, correctness, test evidence, and maintainability
from 0 to 2 each. Value needs at least 1 point. Review applies to the exact head
commit. See the [maintainer guide](docs/maintainers.md) for the scoring command.
