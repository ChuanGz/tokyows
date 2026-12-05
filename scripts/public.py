import re
import subprocess
import sys
from pathlib import Path

GITHUB_COMMITTER = ("GitHub", "noreply@github.com")

ROOT_FILES = {
    ".editorconfig", ".gitattributes", ".gitignore", ".gitmessage", ".node-version",
    "LICENSE", "NOTICE", "CODE_OF_CONDUCT.md", "CONTRIBUTING.md", "README.md",
    "SECURITY.md", "Directory.Build.props", "TokyoWS.slnx", "global.json",
}
SPECIAL_FILES = {".github/CODEOWNERS", "src/web/eslint.config.mjs"}
SUFFIXES = {
    ".github": {".md", ".yml", ".yaml"},
    ".githooks": {""},
    "docs": {".md"},
    "scripts": {"", ".py", ".sh"},
    "src": {".cs", ".csproj", ".tsx", ".ts", ".html", ".css", ".json", ".svg"},
    "tests": {".cs", ".csproj", ".json", ".ts", ".tsx"},
    "tools": {".cs", ".csproj", ".json"},
    "samples": {".md", ".json"},
}
JSON_FILES = {
    "package.json", "package-lock.json", "packages.lock.json", "tsconfig.json",
    "goal-tracker.json", "goal-tracker-sprint.json",
}
BLOCKED_PARTS = {
    "data", ".local", "bin", "obj", "dist", "node_modules", "coverage", "testresults",
    "settings", "secrets", "agents", "models", "teams", "config",
}
BODY_RULES = [
    re.compile(rb"/(?:Users|home)/[^\s/\"']+/", re.I),
    re.compile(rb"[A-Z]:[\\/](?:Users|Documents and Settings)[\\/]", re.I),
    re.compile(rb"\b[A-Z0-9_.-]+\.(?:internal|corp|local)\b", re.I),
    re.compile(rb"(?i)\b(?:password|passwd|pwd|api[_-]?key|token|secret)\b[\"']?\s*[:=]\s*[\"'][^\"'\s]{6,}[\"']"),
]
TITLE = re.compile(r"(?:build|chore|ci|docs|feat|fix|perf|refactor|revert|test)\([a-z][a-z0-9-]*\): [^\n]{5,72}")
PUBLIC_IDENTITIES = {
    ("ChuanGz", "11769112+ChuanGz@users.noreply.github.com"),
    ("TokyoWS Agent", "tokyows-agent@users.noreply.github.com"),
    ("tokyows-repo-agent[bot]", "365116892+tokyows-repo-agent[bot]@users.noreply.github.com"),
}
PUBLIC_EMAILS = {email for _, email in PUBLIC_IDENTITIES}


def git(*args):
    return subprocess.check_output(["git", *args])


def fail(reason):
    raise SystemExit(f"Public check blocked: {reason}. Review locally.")


def private_terms():
    path = Path(".local/private-terms.txt")
    if path.is_symlink():
        fail("private terms must be a local regular file")
    if not path.exists():
        return []
    return [
        line.strip().casefold().encode()
        for line in path.read_text(encoding="utf-8").splitlines()
        if line.strip() and not line.lstrip().startswith("#")
    ]


def check_content(blob, terms):
    lowered = blob.decode("utf-8", errors="replace").casefold().encode()
    if any(rule.search(blob) for rule in BODY_RULES) or any(term in lowered for term in terms):
        fail("a private identifier or configuration value matched")


def check_file(path, mode, oid, terms, seen):
    parts = Path(path).parts
    leaf = Path(path).name
    suffix = Path(path).suffix
    if (
        mode not in ("100644", "100755")
        or any(part.lower() in BLOCKED_PARTS for part in parts)
        or any(c in path for c in "\r\n\t\\")
        or (len(parts) == 1 and path not in ROOT_FILES)
        or (len(parts) > 1 and suffix not in SUFFIXES.get(parts[0], ())
            and path not in SPECIAL_FILES)
        or (suffix == ".json" and leaf not in JSON_FILES and path not in ROOT_FILES)
    ):
        fail("a path or Git object type is outside the public allowlist")
    check_content(path.encode(), terms)
    if oid in seen:
        return
    if int(git("cat-file", "-s", oid)) > 1_000_000:
        fail("a tracked file exceeds 1 MB")
    blob = git("cat-file", "blob", oid)
    if b"\x00" in blob or blob.startswith(b"version https://git-lfs.github.com/spec/v1"):
        fail("a binary or LFS reference was staged")
    check_content(blob, terms)
    seen.add(oid)


def check_tree(entries, terms, seen, indexed=False):
    for entry in entries.split(b"\0"):
        if not entry:
            continue
        meta, path = entry.decode().split("\t", 1)
        mode, field, last = meta.split()
        if indexed and last != "0":
            fail("the index has an unresolved merge")
        check_file(path, mode, field if indexed else last, terms, seen)


def check_message(message, terms):
    check_content(message, terms)
    lines = message.decode().splitlines()
    if not lines or not TITLE.fullmatch(lines[0]):
        fail("commit subject must use type(scope): outcome")
    if any(line.startswith(("Co-authored-by:", "Signed-off-by:")) for line in lines):
        fail("commit trailers must not publish personal identity")


def commit_id(value):
    if not re.fullmatch(r"(?:[0-9a-f]{40}|[0-9a-f]{64})", value):
        fail("history requires a full Git commit ID")
    return value


def reachable(revision):
    commits = subprocess.check_output(
        ["git", "rev-list", "--stdin", "--"], input=f"{revision}\n".encode()
    )
    return commits.decode().splitlines()


def main():
    command = sys.argv[1]
    terms = private_terms()
    if command == "message":
        check_message(sys.stdin.buffer.read(), terms)
        return
    if command == "staged":
        check_tree(git("ls-files", "--stage", "-z"), terms, set(), indexed=True)
        return
    if command != "history":
        fail("unknown check mode")
    revision = commit_id(sys.argv[2])
    published = set(reachable(commit_id(sys.argv[3]))) if len(sys.argv) > 3 else set()
    seen = set()
    for commit in reachable(revision):
        check_tree(git("ls-tree", "-rz", commit), terms, seen)
        if commit in published:
            continue
        info = git("show", "-s", "--format=%an%x00%ae%x00%cn%x00%ce%x00%B", commit)
        author, author_email, committer, committer_email, message = info.split(b"\0", 4)
        committer_identity = (committer.decode(), committer_email.decode())
        made_on_github = committer_identity == GITHUB_COMMITTER
        public_github_author = made_on_github and author_email.decode() in PUBLIC_EMAILS
        if (author.decode(), author_email.decode()) not in PUBLIC_IDENTITIES and not public_github_author:
            fail("commit author is outside the public allowlist")
        if committer_identity not in PUBLIC_IDENTITIES and not made_on_github:
            fail("committer is outside the public allowlist")
        check_message(message, terms)


if __name__ == "__main__":
    main()
