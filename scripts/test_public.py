import os
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path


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

    @unittest.skipUnless(hasattr(os, "symlink"), "requires symbolic links")
    def test_symbolic_link_is_blocked(self):
        (self.root / "README.md").symlink_to("data/notes")
        self.git("add", "README.md")
        self.assertEqual(self.check("staged")[0], 1)


if __name__ == "__main__":
    unittest.main()
