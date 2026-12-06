import io
import json
import os
import unittest
from unittest.mock import patch

import sonar


HEAD = "a" * 64


def check(**changes):
    return {
        "id": 1, "head_sha": HEAD, "app": {"slug": "sonarcloud"},
        "name": "SonarCloud Code Analysis", "status": "completed",
        "conclusion": "success", **changes,
    }


class SonarGateTests(unittest.TestCase):
    def test_exact_head_from_sonarcloud_passes(self):
        self.assertEqual(sonar.gate_state([check()], HEAD), "success")

    def test_old_head_and_forged_producer_do_not_pass(self):
        for changes in ({"head_sha": "b" * 64}, {"app": {"slug": "github-actions"}}, {"name": "sonar"}):
            with self.subTest(changes=changes):
                self.assertEqual(sonar.gate_state([check(**changes)], HEAD), "pending")

    def test_missing_pending_and_unsuccessful_results_do_not_pass(self):
        self.assertEqual(sonar.gate_state([], HEAD), "pending")
        self.assertEqual(sonar.gate_state([check(status="in_progress")], HEAD), "pending")
        for conclusion in ("failure", "skipped", "cancelled", "neutral", "timed_out", None):
            with self.subTest(conclusion=conclusion):
                self.assertEqual(sonar.gate_state([check(conclusion=conclusion)], HEAD), "failure")

    def test_latest_analysis_supersedes_previous_success(self):
        self.assertEqual(sonar.gate_state([check(), check(id=2, status="queued")], HEAD), "pending")
        self.assertEqual(sonar.gate_state([check(id=2, conclusion="failure"), check()], HEAD), "failure")

    def test_check_pagination_is_not_limited_to_first_page(self):
        first = io.BytesIO(json.dumps({"check_runs": [check(app={})] * 100}).encode())
        second = io.BytesIO(json.dumps({"check_runs": [check()]}).encode())
        with patch("sonar.urllib.request.urlopen", side_effect=[first, second]) as request:
            checks = sonar.fetch_checks("example/repo", HEAD, "synthetic")
        self.assertEqual(sonar.gate_state(checks, HEAD), "success")
        self.assertIn("page=2", request.call_args.args[0].full_url)
        self.assertEqual(request.call_args.args[0].get_header("Authorization"), "Bearer synthetic")

    def test_polling_succeeds_without_a_sonar_secret(self):
        env = {"GITHUB_REPOSITORY": "example/repo", "SONAR_HEAD": HEAD, "GH_TOKEN": "synthetic"}
        with patch.dict(os.environ, env, clear=True), patch("sonar.fetch_checks", return_value=[check()]):
            with patch("builtins.print"):
                sonar.main()

    def test_timeout_and_api_errors_fail_closed(self):
        env = {"GITHUB_REPOSITORY": "example/repo", "SONAR_HEAD": HEAD, "GH_TOKEN": "synthetic"}
        with patch.dict(os.environ, env, clear=True), patch("sonar.time.monotonic", side_effect=[0, 901]):
            with self.assertRaisesRegex(SystemExit, "Enable Automatic Analysis"):
                sonar.main()
        with patch.dict(os.environ, env, clear=True), patch("sonar.fetch_checks", side_effect=OSError("API unavailable")):
            with self.assertRaises(OSError):
                sonar.main()

    def test_bad_repository_or_revision_is_rejected_before_any_request(self):
        for repository, head in (("example/repo/extra", HEAD), ("example/repo", "HEAD")):
            env = {"GITHUB_REPOSITORY": repository, "SONAR_HEAD": head, "GH_TOKEN": "synthetic"}
            with patch.dict(os.environ, env, clear=True), patch("sonar.fetch_checks") as request:
                with self.assertRaises(SystemExit):
                    sonar.main()
                request.assert_not_called()


if __name__ == "__main__":
    unittest.main()
