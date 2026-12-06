# Maintainer setup

## Before importing code

Install the hooks from the [project tables](project.md). Install the pinned
Gitleaks with `./scripts/install-gitleaks /path/on/your/PATH` or use a trusted
installation of the same release. Put local deny terms, one literal per line,
in `.local/private-terms.txt`. Use it for private names, domains, projects, and
other known identifiers. Review candidate files and commit metadata locally.
Automated matching has limited coverage for unfamiliar names and context.
Local deny terms stay on your machine; CI does not receive this private list.

Personal and GitHub noreply emails are allowed for authors and committers.
Standard commit trailers are allowed. Private terms and credential patterns
are still checked in names, emails, messages, trailers, paths, and file contents,
including historical commits. There are no commit-SHA exceptions. A parentless
`Initial commit` and standard Git/PR merge subjects on actual merge commits are
recognized by their structure; their files and metadata receive all private-data
and secret checks. Ordinary commits require `type(scope): outcome`.
The pre-commit hook checks identity and staged files, commit-msg checks the
message, and pre-push scans history and blocks direct pushes to `main`.

GitHub and Sonar should receive only material already cleared for release. Use
synthetic files when demonstrating a rejection. Hooks are local safeguards;
required server checks and maintainer review remain essential.

## On GitHub

1. Keep the dedicated GitHub App's credentials outside this repository. Preserve
   the **TokyoWS agent branch ownership** ruleset: only the repository owner and
   app may create or update upstream `agent/*` branches. This does not restrict
   PR authors or fork branches. Community developers and agents use forks or
   other upstream branch names when they have write access. `AGENT_LOGIN` is no
   longer a CI or scoring authorization setting.
2. Enable secret scanning, push protection, private vulnerability reporting,
   and Dependabot alerts. Keep fork workflow tokens read-only and secrets
   withheld. Use GitHub-hosted runners for contributor code. Never use
   `pull_request_target` or `workflow_run` to execute contributor code with
   secrets or write credentials. GitHub's approval of a fork workflow run is
   separate from review, scoring, and SonarCloud analysis.
3. Bind the public project to SonarCloud and enable **Administration > Analysis
   Method > Automatic Analysis**. Install/authorize the SonarCloud GitHub App for
   this repository and enable PR analysis. This is a one-time service setting;
   each analysis then runs without a maintainer click. The CI `sonar` job polls
   GitHub with only `contents: read` and `checks: read`, accepts only a successful
   `SonarCloud Code Analysis` check from the `sonarcloud` app on the exact head,
   and fails for a red, skipped, cancelled, absent, or timed-out result. An API
   error also fails the check. No Sonar token, protected environment, build, or
   contributor-provided artifact is needed by the analysis integration.
4. Automatic Analysis has partial C# support and does not import test coverage
   or external analyzer reports. The owner selected this tradeoff to support
   unattended fork analysis without exposing secrets. Keep the existing CI
   builds, tests, source rules, locked dependency restores, NuGet auditing,
   npm auditing, and Gitleaks. Configure a failing Sonar quality gate compatible
   with automatic analysis; verify its result using a clean synthetic PR.
   Remove/revoke the unused `SONAR_TOKEN` and retire the `sonar-analysis`
   environment when no other workflow uses them. Do not move that token to a
   repository secret. `SONAR_ORG` and `SONAR_PROJECT` are no longer needed by CI.
5. Protect `main` with required PRs, at least one maintainer approval, approval
   of the latest push, stale approval dismissal, resolved conversations, and
   code-owner review of gate changes. Require `security`, `quality`, `sonar`,
   and `maintainer-score` from GitHub Actions. Also require the native
   `SonarCloud Code Analysis` check from the installed SonarCloud integration;
   this prevents a PR from replacing the polling script with a false success.
   Keep strict up-to-date checks, deletion protection, and force-push blocking.
   Contributors and agents must not change rulesets or write commit statuses.
6. Keep bypass authority with the human maintainer only and set it to **For
   pull requests only**. An agent's ownership of `agent/*` is not permission to
   bypass main's review or quality gates. Remove agent bypass from the main
   ruleset while preserving its existing agent-branch ownership bypass. A
   maintainer should use bypass only for an audited exceptional case.

## Remaining service and ruleset setup

The implementation does not edit GitHub rulesets or merge any PR. A read-only
inspection of **TokyoWS review and quality gates** (ID `28807170`) on
2026-12-06 found these remaining changes:

| Setting | Observed | Required |
| --- | --- | --- |
| Required checks | `security`, `quality`, `sonar` | Add `maintainer-score` from GitHub Actions and native `SonarCloud Code Analysis` from SonarCloud. |
| Required approving reviews | 0 | Require at least 1 maintainer approval. |
| Last push approval / code-owner review | Both false | Enable both; retain stale approval dismissal and resolved conversations. |
| Main bypass | Admin role and agent app use `always` | Confirm the owner's PR-only change is effective; retain human PR-only bypass and remove the agent app from main bypass. |
| Agent branch ownership | Active ruleset `28807656` restricts creation/update of `agent/*` and `agent/**/*` to owner/app | Preserve unchanged. |
| SonarCloud service | Automatic Analysis has not been verified from this checkout | Enable it once, confirm the app check name/source, and rerun CI on the current head. |

The API snapshot conflicts with the reported PR-only bypass change. Verify the
current effective rules in GitHub before merging. Until the missing requirements
are enabled, repository code alone cannot guarantee that every external PR
receives maintainer review. Even after setup, authorized human bypass remains
an explicit exception; it must never be granted to contributors or agents.
The Sonar gate deliberately fails until Automatic Analysis produces a result.
If the installed app uses a different check name, verify its identity and update
the poller and required check together; never accept arbitrary check producers.

## Score a PR

Use **Actions > Score PR > Run workflow** on `main`. Only the repository owner
(the current maintainer) may start or rerun scoring. Enter the PR number, exact
reviewed head ID, and five scores from 0 to 2: user value, scope, correctness,
test evidence, and maintainability. A passing score requires at least 8/10 and
positive user value. External human and AI-agent PRs, including forks, follow
the same rubric and can never score themselves.

The trusted workflow reads PR metadata through the GitHub API without checking
out contributor code. It rejects the wrong base repository or branch, a closed
PR, an outdated head, missing review sections or issue link, placeholder flow,
and malformed scores. Review linked issue value, evidence quality, dependency
license rights, workflow changes, and the current SonarCloud result before
scoring. Scores apply only to that commit; each new head needs a fresh score.
Do not approve this change with an automated self-assigned score.

## Verify the boundary

Run `python -m unittest discover -s scripts -p 'test_*.py'` and `./scripts/verify`.
Regression tests use temporary Git repositories and synthetic API responses to
exercise community identities/trailers, private-data rejection, exact-head Sonar
results, and the trusted scoring workflow. Run real Gitleaks on staged content
and full history before publishing. After service setup, also verify a real fork
PR: CI runs without secrets, Sonar reports the same head, and merge remains
blocked until the maintainer approves and records at least 8/10. Repeat with a
new push to prove an old score does not satisfy the gate. Local fixtures do not
prove that live GitHub settings enforce these requirements.

Merge with a conventional title. The existing Apache license root and Git history
are retained. Use the feature flag to disable an affected feature. If reverting,
check rollback notes and preserve all checks on the restored version.
