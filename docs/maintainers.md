# Maintainer setup

## Before importing code

Install the hooks from the [project tables](project.md). Install the pinned
Gitleaks with `./scripts/install-gitleaks /path/on/your/PATH` or use a trusted
installation of the same release. Put local deny terms, one literal per line,
in `.local/private-terms.txt`. Use it for private names, domains, projects, and
other known identifiers. Review candidate files and commit metadata locally.
Automated matching has limited coverage for unfamiliar names and context.

GitHub and Sonar should receive only material already cleared for release. Use
synthetic files when demonstrating a rejection.

## On GitHub

1. Install a dedicated GitHub App for agent branches and PRs. Keep its
   credentials outside this repo and set `AGENT_LOGIN` to its bot login.
   Grant it access only to this repository. Allow the app and the repository
   owner to create and update upstream agent branches. CI accepts same-repository
   PRs from either identity. Use the allowlisted public Git identity for new
   commits and select the GitHub-provided noreply address for web merges.
2. Enable secret scanning, push protection, and private vulnerability reporting.
   Use Dependabot alerts for dependency monitoring.
3. Bind the clean project to SonarQube Cloud OSS, disable automatic analysis,
   and set `SONAR_ORG` and `SONAR_PROJECT`. Store the scoped
   `SONAR_TOKEN` secret only on the `sonar-analysis` environment. Require a
   maintainer to review the exact commit and approve that environment before
   releasing its secret to the scan. Use the lowest-privilege analysis token. Confirm coverage imports and a failing scanner gate with clean test code.
4. Protect `main` with required PRs, approval of the latest push, resolved
   conversations, and required statuses `security`, `quality`, `sonar`, and
   `maintainer-score` from the expected integration. Block force-pushes.
   Protect gate changes with maintainer review. Keep the maintainer's privilege
   separate from the agent, and withhold agent permission to change rulesets or
   write commit statuses.
5. Verify the effective rules before announcing publication. Prove that an
   unapproved source, a stale score, a direct push, and a red Sonar result fail.

## Score a PR

Use **Actions → Score PR → Run workflow** on `main`. Enter the reviewed commit
SHA and five scores from 0 to 2. A score applies only to that commit. The workflow
rejects an outdated SHA, a PR outside the approved author list, or missing
review sections. Review linked issue value, evidence quality, and dependency
license rights before scoring.

Merge with a conventional title and an approved public identity. The existing
Apache license commit is retained as the repository root.

Commits that GitHub creates, such as web edits and merges, pass the history
check when their author email is an allowlisted noreply address. In the
maintainer's GitHub email settings, keep the email address private so web
commits use the `users.noreply.github.com` address. Give every web commit a
`type(scope): outcome` title. Merge with **Create a merge commit**, with the
merge commit title set to the PR title and a blank message.

The history check reads every snapshot for private terms and secrets. It checks
author, committer, and message only for commits that are not yet published.
CI treats the PR base or the previous push as published, and the pre-push hook
uses the remote branch or `origin/main`. Commits already on `main` cannot be
rewritten, so they need no exception list.

Use the feature flag to disable an affected feature. If reverting a commit,
check its rollback notes and preserve all checks on the restored version.
