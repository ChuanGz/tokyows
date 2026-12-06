import copy
import io
import json
import os
import unittest
from pathlib import Path
from unittest.mock import patch


ROOT = Path(__file__).resolve().parent.parent
WORKFLOW = (ROOT / ".github/workflows/review.yml").read_text(encoding="utf-8")
SOURCE = "\n".join(
    line[10:] for line in WORKFLOW.split("          python3 - <<'PY'\n", 1)[1].rsplit("          PY", 1)[0].splitlines()
)
HEAD = "a" * 64
BODY = "\n".join(f"## {name}\nComplete." for name in (
    "Issue", "Value and impact", "Flow", "Evidence", "Rollback", "Project tables"
)) + "\nFixes #25\n```mermaid\nflowchart LR\n A[Contribution] --> B[Maintainer review]\n```"


class MaintainerReviewTests(unittest.TestCase):
    def setUp(self):
        self.env = {
            "GITHUB_REPOSITORY": "example/repo", "GITHUB_REPOSITORY_OWNER": "maintainer",
            "GITHUB_REF": "refs/heads/main", "GITHUB_ACTOR": "maintainer",
            "GITHUB_TRIGGERING_ACTOR": "maintainer", "GH_TOKEN": "synthetic",
            "PR": "25", "HEAD": HEAD, "VALUE": "2", "SCOPE": "2",
            "CORRECTNESS": "2", "EVIDENCE": "1", "MAINTENANCE": "1",
        }
        self.pull = {
            "state": "open", "body": BODY, "user": {"login": "external-developer"},
            "base": {"ref": "main", "repo": {"full_name": "example/repo"}},
            "head": {"sha": HEAD, "repo": {"full_name": "external/fork"}},
        }
        self.posts = []

    def response(self, request, timeout):
        self.assertEqual(timeout, 30)
        if request.get_method() == "POST":
            self.posts.append((request.full_url, json.loads(request.data)))
            result = {}
        else:
            result = self.pull
        return io.BytesIO(json.dumps(result).encode())

    def run_review(self):
        with patch.dict(os.environ, self.env, clear=True), patch("urllib.request.urlopen", side_effect=self.response):
            exec(compile(SOURCE, "review.yml", "exec"), {})

    def test_maintainer_can_score_external_humans_and_agents_from_forks(self):
        for author in ("external-developer", "community-agent[bot]", "maintainer"):
            with self.subTest(author=author):
                self.pull["user"]["login"] = author
                self.run_review()
                url, status = self.posts[-1]
                self.assertTrue(url.endswith(f"statuses/{HEAD}"))
                self.assertEqual(status, {"state": "success", "context": "maintainer-score", "description": "Maintainer score: 8/10"})

    def test_external_actor_or_rerunner_cannot_score(self):
        for key in ("GITHUB_ACTOR", "GITHUB_TRIGGERING_ACTOR"):
            for actor in ("external-developer", "community-agent[bot]"):
                with self.subTest(key=key, actor=actor):
                    env = self.env | {key: actor}
                    with patch.dict(self.env, env), self.assertRaisesRegex(SystemExit, "Only the maintainer"):
                        self.run_review()
                    self.assertEqual(self.posts, [])

    def test_feature_branch_dispatch_cannot_score(self):
        self.env["GITHUB_REF"] = "refs/heads/community"
        with self.assertRaises(SystemExit):
            self.run_review()
        self.assertEqual(self.posts, [])

    def test_stale_head_closed_pr_and_wrong_base_are_rejected(self):
        original = copy.deepcopy(self.pull)
        for field, value in (("head", {"sha": "b" * 64}), ("state", "closed"),
                             ("base", {"ref": "dev", "repo": {"full_name": "example/repo"}}),
                             ("base", {"ref": "main", "repo": {"full_name": "external/fork"}})):
            with self.subTest(field=field, value=value):
                self.pull = copy.deepcopy(original) | {field: value}
                with self.assertRaises(SystemExit):
                    self.run_review()
                self.assertEqual(self.posts, [])

    def test_seven_points_and_zero_user_value_fail(self):
        for scores in (("1", "2", "2", "1", "1"), ("0", "2", "2", "2", "2")):
            with self.subTest(scores=scores):
                self.env.update(zip(("VALUE", "SCOPE", "CORRECTNESS", "EVIDENCE", "MAINTENANCE"), scores))
                with self.assertRaisesRegex(SystemExit, "8/10"):
                    self.run_review()
                self.assertEqual(self.posts[-1][1]["state"], "failure")

    def test_bad_scores_and_inputs_never_publish_success(self):
        for key, value in (("VALUE", "3"), ("VALUE", "-1"), ("EVIDENCE", "1.5"),
                           ("PR", "../statuses"), ("HEAD", "HEAD")):
            with self.subTest(key=key, value=value):
                with patch.dict(self.env, {key: value}), self.assertRaises(SystemExit):
                    self.run_review()
                self.assertEqual(self.posts, [])

    def test_template_and_issue_evidence_are_still_required(self):
        for body in (None, BODY.replace("Fixes #25", "No issue"), BODY.replace("## Evidence", "Evidence"),
                     BODY.replace("```mermaid", "```text"), BODY + "\nObservable result"):
            with self.subTest(body=body):
                self.pull["body"] = body
                with self.assertRaises(SystemExit):
                    self.run_review()
                self.assertEqual(self.posts, [])

    def test_api_error_cannot_publish_a_score(self):
        with patch.dict(os.environ, self.env, clear=True), patch("urllib.request.urlopen", side_effect=OSError("API unavailable")):
            with self.assertRaises(OSError):
                exec(compile(SOURCE, "review.yml", "exec"), {})
        self.assertEqual(self.posts, [])

    def test_ci_has_no_secret_or_privileged_pr_execution(self):
        ci = (ROOT / ".github/workflows/ci.yml").read_text(encoding="utf-8")
        public_ci, scanner = ci.split("  sonar-scanner:", 1)
        self.assertNotIn("secrets.", public_ci)
        self.assertIn("environment: sonar-analysis", scanner)
        self.assertIn("secrets.SONAR_TOKEN", scanner)
        for forbidden in ("pull_request_target", "workflow_run", "statuses: write", "AGENT_LOGIN", "PR_AUTHOR", "HEAD_REPO"):
            self.assertNotIn(forbidden, ci)
        self.assertIn('github.event.pull_request.head.repo.full_name == github.repository', ci)
        self.assertIn('fork-sonar/$PR', ci)
        self.assertIn("gitleaks", ci)
        self.assertIn("audit --audit-level=high", ci)
        self.assertIn("./scripts/verify", ci)
        self.assertIn("github.event.pull_request.head.sha || github.sha", ci)
        self.assertNotIn("actions/checkout", WORKFLOW)
        self.assertIn("github.triggering_actor == github.repository_owner", WORKFLOW)

    def test_fork_scanner_requires_owner_and_separates_secret_from_status_writer(self):
        workflows = ROOT / ".github/workflows"
        fork = (workflows / "scan-fork.yml").read_text(encoding="utf-8")
        scanner = fork.split("  scan:", 1)[1].split("  report:", 1)[0]
        self.assertIn("workflow_dispatch:", fork)
        self.assertIn("github.ref == 'refs/heads/main'", fork)
        self.assertIn("github.actor == github.repository_owner", fork)
        self.assertIn("github.triggering_actor == github.repository_owner", fork)
        self.assertIn(".head.sha == $head", fork)
        report = fork.split("  report:", 1)[1]
        self.assertIn("statuses: write", report)
        self.assertNotIn("actions/checkout", report)
        self.assertNotIn("secrets.", report)
        self.assertIn("environment: sonar-analysis", scanner)
        self.assertIn("secrets.SONAR_TOKEN", scanner)
        self.assertNotIn("statuses: write", scanner)


if __name__ == "__main__":
    unittest.main()
