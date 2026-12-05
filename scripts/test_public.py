import os
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch


SCRIPT = Path(__file__).with_name("public.py").resolve()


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

    def head(self):
        return self.git("rev-parse", "HEAD").stdout.decode().strip()

    def check_history(self, published=None):
        return self.check("history", self.head(), *([published] if published else []))

    def commit_as(self, name, email, content):
        self.write("README.md", content)
        self.git("add", "README.md")
        self.git("-c", f"user.name={name}", "-c", f"user.email={email}", "commit", "-qm", "docs(readme): add synthetic test label")
        return self.head()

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

    def test_verified_github_app_commit_identity_is_accepted(self):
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

    def test_unapproved_commit_identity_is_blocked(self):
        self.write("README.md", "# Goal tracker")
        self.git("add", "README.md")
        self.git("config", "user.name", "Synthetic Human")
        self.git("commit", "-qm", "docs(readme): add synthetic test label")
        self.assertEqual(self.check_history()[0], 1)

    def test_github_merge_requires_an_allowlisted_public_author_email(self):
        self.write("README.md", "# Goal tracker")
        self.git("add", "README.md")
        self.git("commit", "-qm", "docs(readme): add synthetic test label")
        base = self.git("rev-parse", "HEAD").stdout.decode().strip()
        self.write("README.md", "# Updated goal tracker")
        self.git("commit", "-qam", "docs(readme): update synthetic test label")
        feature = self.git("rev-parse", "HEAD").stdout.decode().strip()
        for email, expected in (
            ("11769112+ChuanGz@users.noreply.github.com", 0),
            ("owner@example.test", 1),
        ):
            with self.subTest(email=email), patch.dict(os.environ, {
                "GIT_AUTHOR_NAME": "Repository Owner",
                "GIT_AUTHOR_EMAIL": email,
                "GIT_COMMITTER_NAME": "GitHub",
                "GIT_COMMITTER_EMAIL": "noreply@github.com",
            }):
                merge = self.git(
                    "commit-tree", f"{feature}^{{tree}}", "-p", base, "-p", feature,
                    "-m", "fix(repo): merge synthetic public change",
                ).stdout.decode().strip()
                self.git("update-ref", "HEAD", merge)
                self.assertEqual(self.check_history()[0], expected)

    def test_github_web_edit_requires_an_allowlisted_public_author_email(self):
        self.commit_as("TokyoWS Agent", "tokyows-agent@users.noreply.github.com", "# Goal tracker")
        for email, expected in (
            ("11769112+ChuanGz@users.noreply.github.com", 0),
            ("owner@example.test", 1),
        ):
            with self.subTest(email=email), patch.dict(os.environ, {
                "GIT_COMMITTER_NAME": "GitHub",
                "GIT_COMMITTER_EMAIL": "noreply@github.com",
            }):
                self.commit_as("Repository Owner", email, f"# Edited on the web by {expected}")
                self.assertEqual(self.check_history()[0], expected)
                self.git("reset", "-q", "--hard", "HEAD~1")

    def test_public_email_with_a_local_committer_still_needs_the_public_name(self):
        self.commit_as("Repository Owner", "11769112+ChuanGz@users.noreply.github.com", "# Goal tracker")
        self.assertEqual(self.check_history()[0], 1)

    def test_published_commits_skip_metadata_but_new_commits_are_checked(self):
        published = self.commit_as("Synthetic Human", "human@example.test", "# Goal tracker")
        self.assertEqual(self.check_history()[0], 1)
        self.assertEqual(self.check_history(published), (0, ""))
        self.commit_as("TokyoWS Agent", "tokyows-agent@users.noreply.github.com", "# Updated goal tracker")
        self.assertEqual(self.check_history(published), (0, ""))
        self.commit_as("Synthetic Human", "human@example.test", "# Goal tracker again")
        self.assertEqual(self.check_history(published)[0], 1)

    def test_published_commits_still_have_their_content_checked(self):
        terms = "Willow Exampleperson"
        self.write(".local/private-terms.txt", terms)
        published = self.commit_as("TokyoWS Agent", "tokyows-agent@users.noreply.github.com", terms)
        code, output = self.check_history(published)
        self.assertEqual(code, 1)
        self.assertNotIn(terms, output)

    def test_published_revision_must_be_a_full_commit_id(self):
        self.commit_as("TokyoWS Agent", "tokyows-agent@users.noreply.github.com", "# Goal tracker")
        code, output = self.check_history("HEAD")
        self.assertEqual(code, 1)
        self.assertIn("full Git commit ID", output)

    @unittest.skipUnless(hasattr(os, "symlink"), "requires symbolic links")
    def test_symbolic_link_is_blocked(self):
        (self.root / "README.md").symlink_to("data/notes")
        self.git("add", "README.md")
        self.assertEqual(self.check("staged")[0], 1)


if __name__ == "__main__":
    unittest.main()
