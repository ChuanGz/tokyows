import os
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path


SCRIPT = Path(__file__).with_name("public.py").resolve()
ROOT = SCRIPT.parent.parent
SHELL = shutil.which("sh") or str(Path(shutil.which("git")).resolve().parent.parent / "bin/sh.exe")


class PublicGuardTests(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.root = Path(folder.name)
        self.git("init", "-q")
        self.git("config", "user.name", "TokyoWS Agent")
        self.git("config", "user.email", "tokyows-agent@users.noreply.github.com")
        self.git("config", "core.hooksPath", ".disabled-hooks")

    def git(self, *args):
        return subprocess.run(
            ["git", *args], cwd=self.root, check=True, capture_output=True
        )

    def write(self, filename, content):
        path = self.root / filename
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(content, encoding="utf-8")

    def check(self, *args, message=None):
        result = subprocess.run(
            [sys.executable, str(SCRIPT), *args],
            cwd=self.root,
            input=message,
            capture_output=True,
            text=True,
            check=False,
        )
        return result.returncode, result.stderr

    def check_history(self):
        revision = self.git("rev-parse", "HEAD").stdout.decode().strip()
        return self.check("history", revision)

    def test_history_requires_a_full_commit_id(self):
        code, output = self.check("history", "HEAD")
        self.assertEqual(code, 1)
        self.assertIn("full Git commit ID", output)

    def test_commit_message_is_read_from_standard_input(self):
        self.assertEqual(self.check("message", message="docs(readme): update setup notes"), (0, ""))
        code, output = self.check("message", message="Update setup notes")
        self.assertEqual(code, 1)
        self.assertIn("commit subject", output)

    def test_clean_synthetic_candidate_passes(self):
        self.write("README.md", "# Goal tracker\n")
        self.git("add", "README.md")
        self.assertEqual(self.check("staged"), (0, ""))

    def test_force_added_data_is_blocked(self):
        self.write(".gitignore", "/data/\n")
        self.write("data/demo/goal-tracker.json", "{}")
        self.git("add", "-f", "data/demo/goal-tracker.json")
        self.assertEqual(self.check("staged")[0], 1)

    def test_private_name_in_an_old_commit_remains_blocked(self):
        terms = "Willow Exampleperson"
        self.write(".local/private-terms.txt", terms)
        self.write("README.md", terms)
        self.git("add", "README.md")
        self.git("commit", "-qm", "docs(readme): add synthetic test label")
        self.write("README.md", "# Goal tracker")
        self.git("commit", "-qam", "docs(readme): remove synthetic test label")
        self.assertEqual(self.check("staged"), (0, ""))
        code, output = self.check_history()
        self.assertEqual(code, 1)
        self.assertNotIn(terms, output)

    def test_credential_and_local_path_are_blocked(self):
        fake_path = "/" + "/".join(("Users", "demo", "settings.xml"))
        fake_credential = "passwd" + ' = "' + "example-only" + '"'
        for probe in (fake_path, fake_credential):
            with self.subTest(probe=probe):
                self.write("README.md", probe)
                self.git("add", "README.md")
                code, output = self.check("staged")
                self.assertEqual(code, 1)
                self.assertNotIn(probe, output)

    def test_github_app_commit_identity_is_accepted(self):
        self.write("README.md", "# Goal tracker")
        self.git("add", "README.md")
        self.git("config", "user.name", "tokyows-repo-agent[bot]")
        self.git("config", "user.email", "365116892+tokyows-repo-agent[bot]@users.noreply.github.com")
        self.git("commit", "-qm", "docs(readme): add synthetic test label")
        self.assertEqual(self.check_history(), (0, ""))

    def test_repository_owner_public_commit_identity_is_accepted(self):
        self.write("README.md", "# Goal tracker")
        self.git("add", "README.md")
        self.git("config", "user.name", "ChuanGz")
        self.git("config", "user.email", "11769112+ChuanGz@users.noreply.github.com")
        self.git("commit", "-qm", "docs(readme): add synthetic test label")
        self.assertEqual(self.check_history(), (0, ""))

    def test_external_humans_and_agents_can_author_and_commit(self):
        for name, email in (
            ("Synthetic Human", "developer@example.com"),
            ("External Developer", "12345+developer@users.noreply.github.com"),
            ("Community Agent", "agent@example.org"),
            ("community-helper[bot]", "67890+community-helper[bot]@users.noreply.github.com"),
        ):
            with self.subTest(name=name):
                self.write("README.md", f"# Goal tracker by {name}")
                self.git("add", "README.md")
                self.git("config", "user.name", name)
                self.git("config", "user.email", email)
                self.git("commit", "-qm", "docs(readme): add synthetic test label")
                self.assertEqual(self.check("identity"), (0, ""))
                self.assertEqual(self.check_history(), (0, ""))

    def test_standard_trailers_and_distinct_committer_are_accepted(self):
        self.write("README.md", "# Goal tracker")
        self.git("add", "README.md")
        self.git("config", "user.name", "External Maintainer")
        self.git("config", "user.email", "maintainer@example.org")
        message = (
            "docs(readme): add synthetic test label\n\n"
            "Co-authored-by: Community Agent <agent@example.org>\n"
            "Signed-off-by: External Developer <developer@example.com>\n"
            "Reviewed-by: External Reviewer <reviewer@example.net>\n"
        )
        self.assertEqual(self.check("message", message=message), (0, ""))
        self.git("commit", "--author", "External Developer <developer@example.com>", "-qm", message)
        self.assertEqual(self.check_history(), (0, ""))

    def test_private_terms_still_block_identities_and_trailers(self):
        term = "Willow Exampleperson"
        self.write(".local/private-terms.txt", term)
        self.write("README.md", "# Goal tracker")
        self.git("add", "README.md")
        for name in ("user.name", "author.name", "committer.name"):
            with self.subTest(name=name):
                self.git("config", name, term)
                code, output = self.check("identity")
                self.assertEqual(code, 1)
                self.assertNotIn(term, output)
                self.git("commit", "-qm", "docs(readme): add synthetic test label", "--allow-empty")
                self.assertEqual(self.check_history()[0], 1)
                self.git("config", "--unset", name)
                self.git("config", "user.name", "TokyoWS Agent")
        message = f"docs(readme): add synthetic test label\n\nSigned-off-by: {term} <dev@example.org>"
        code, output = self.check("message", message=message)
        self.assertEqual(code, 1)
        self.assertNotIn(term, output)

    def test_secret_in_trailer_is_blocked(self):
        probe = "passwd" + ' = "' + "example-only" + '"'
        code, output = self.check("message", message=f"docs(readme): add synthetic test label\n\nReviewed-by: {probe}")
        self.assertEqual(code, 1)
        self.assertNotIn(probe, output)

    def test_github_merge_message_is_accepted_without_identity_restrictions(self):
        self.write("README.md", "# Goal tracker")
        self.git("add", "README.md")
        self.git("commit", "-qm", "docs(readme): add synthetic test label")
        self.git("checkout", "-qb", "community")
        self.write("CONTRIBUTING.md", "# Community contributions")
        self.git("add", "CONTRIBUTING.md")
        self.git("commit", "-qm", "docs(contributing): welcome community contributions")
        self.git("checkout", "-q", "-")
        self.git("merge", "--no-ff", "community", "-qm", "Merge pull request #23 from developer/community")
        self.assertEqual(self.check_history(), (0, ""))

    def test_initial_commit_is_recognized_only_at_the_root(self):
        self.write("README.md", "# Community contribution")
        self.git("add", "README.md")
        self.git("commit", "-qm", "Initial commit")
        self.assertEqual(self.check_history(), (0, ""))
        self.git("commit", "--allow-empty", "-qm", "Initial commit")
        self.assertEqual(self.check_history()[0], 1)

    def test_merge_subject_requires_actual_merge_parents(self):
        self.write("README.md", "# Community contribution")
        self.git("add", "README.md")
        self.git("commit", "-qm", "Merge pull request #23 from developer/community")
        self.assertEqual(self.check_history()[0], 1)

    def test_standard_branch_merge_preserves_private_metadata_checks(self):
        self.write("README.md", "# Community contribution")
        self.git("add", "README.md")
        self.git("commit", "-qm", "Initial commit")
        self.git("checkout", "-qb", "community")
        self.write("CONTRIBUTING.md", "# Community contributions")
        self.git("add", "CONTRIBUTING.md")
        self.git("commit", "-qm", "docs(contributing): welcome community contributions")
        self.git("checkout", "-q", "-")
        self.git("config", "user.name", "Community Developer")
        self.git("merge", "--no-ff", "community", "-qm", "Merge branch 'community'")
        self.assertEqual(self.check_history(), (0, ""))
        self.write(".local/private-terms.txt", "Community Developer")
        code, output = self.check_history()
        self.assertEqual(code, 1)
        self.assertNotIn("Community Developer", output)

    def test_symbolic_link_is_blocked(self):
        self.write("README.md", "data/notes")
        blob = self.git("hash-object", "-w", "README.md").stdout.decode().strip()
        self.git("update-index", "--add", "--cacheinfo", f"120000,{blob},README.md")
        self.assertEqual(self.check("staged")[0], 1)

    @unittest.skipUnless(shutil.which("gitleaks"), "requires the pinned Gitleaks installation")
    def test_real_gitleaks_blocks_a_synthetic_token_and_redacts_it(self):
        secret = "ghp_" + "aB3dE5fG7hJ9kL2mN4pQ6rS8tU0vW1xY3zA5"
        result = subprocess.run(
            ["gitleaks", "stdin", "--redact=100", "--no-banner", "--log-level=error"],
            input=f"Reviewed-by: {secret}", text=True, capture_output=True, check=False,
        )
        self.assertEqual(result.returncode, 1)
        self.assertNotIn(secret, result.stdout + result.stderr)

    def hook(self, name, *args, message=None):
        for filename in ("scripts/check-public", "scripts/public.py", f".githooks/{name}"):
            target = self.root / filename
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(ROOT / filename, target)
        temp = self.root / ".local/tmp"
        temp.mkdir(parents=True, exist_ok=True)
        result = subprocess.run(
            [SHELL, f".githooks/{name}", *args], cwd=self.root,
            env=os.environ | {"TMPDIR": temp.as_posix()}, input=message,
            capture_output=True, text=True, check=False,
        )
        return result.returncode, result.stdout + result.stderr

    @unittest.skipUnless(shutil.which("gitleaks") and Path(SHELL).exists(), "requires Git shell and Gitleaks")
    def test_commit_hooks_accept_external_identity_and_standard_trailers(self):
        self.git("config", "user.name", "External Developer")
        self.git("config", "user.email", "developer@example.org")
        self.write("README.md", "# Community contribution")
        self.git("add", "README.md")
        self.assertEqual(self.hook("pre-commit"), (0, ""))
        self.write(".git/COMMIT_EDITMSG", "docs(readme): welcome community contributors\n\nSigned-off-by: External Developer <developer@example.org>\n")
        self.assertEqual(self.hook("commit-msg", ".git/COMMIT_EDITMSG"), (0, ""))

    @unittest.skipUnless(shutil.which("gitleaks") and Path(SHELL).exists(), "requires Git shell and Gitleaks")
    def test_commit_message_hook_blocks_secret_trailer(self):
        secret = "ghp_" + "aB3dE5fG7hJ9kL2mN4pQ6rS8tU0vW1xY3zA5"
        self.write(".git/COMMIT_EDITMSG", f"docs(readme): add synthetic test label\n\nReviewed-by: {secret}\n")
        code, output = self.hook("commit-msg", ".git/COMMIT_EDITMSG")
        self.assertEqual(code, 1)
        self.assertNotIn(secret, output)

    def test_push_hook_rejects_main_before_publication(self):
        code, output = self.hook("pre-push", message="refs/heads/community " + "a" * 40 + " refs/heads/main " + "b" * 40 + "\n")
        self.assertEqual(code, 1)
        self.assertIn("Open a pull request", output)

    @unittest.skipUnless(shutil.which("gitleaks") and Path(SHELL).exists(), "requires Git shell and Gitleaks")
    def test_push_hook_allows_community_branch_and_blocks_secret_metadata(self):
        self.write("README.md", "# Community contribution")
        self.git("add", "README.md")
        self.git("config", "user.name", "Community Developer")
        self.git("config", "user.email", "developer@example.org")
        self.git("commit", "-qm", "docs(readme): welcome community contributors")
        head = self.git("rev-parse", "HEAD").stdout.decode().strip()
        update = f"refs/heads/community {head} refs/heads/community {'0' * len(head)}\n"
        self.assertEqual(self.hook("pre-push", message=update), (0, ""))
        secret = "ghp_" + "aB3dE5fG7hJ9kL2mN4pQ6rS8tU0vW1xY3zA5"
        self.git("commit", "--allow-empty", "-qm", f"docs(readme): add synthetic test label\n\nReviewed-by: {secret}")
        head = self.git("rev-parse", "HEAD").stdout.decode().strip()
        update = f"refs/heads/community {head} refs/heads/community {'0' * len(head)}\n"
        code, output = self.hook("pre-push", message=update)
        self.assertEqual(code, 1)
        self.assertNotIn(secret, output)


if __name__ == "__main__":
    unittest.main()
