import json
import os
import re
import time
import urllib.request


def gate_state(checks, head):
    matches = [
        check for check in checks
        if check.get("head_sha") == head
        and check.get("app", {}).get("slug") == "sonarcloud"
        and check.get("name") == "SonarCloud Code Analysis"
    ]
    if not matches:
        return "pending"
    latest = max(matches, key=lambda check: check["id"])
    if latest.get("status") != "completed":
        return "pending"
    return "success" if latest.get("conclusion") == "success" else "failure"


def fetch_checks(repository, head, token):
    checks = []
    page = 1
    while True:
        request = urllib.request.Request(
            f"https://api.github.com/repos/{repository}/commits/{head}/check-runs"
            f"?filter=all&per_page=100&page={page}",
            headers={
                "Authorization": f"Bearer {token}",
                "Accept": "application/vnd.github+json",
                "X-GitHub-Api-Version": "2022-11-28",
            },
        )
        with urllib.request.urlopen(request, timeout=30) as response:
            batch = json.load(response)["check_runs"]
        checks.extend(batch)
        if len(batch) < 100:
            return checks
        page += 1


def main():
    repository = os.environ["GITHUB_REPOSITORY"]
    head = os.environ["SONAR_HEAD"]
    token = os.environ["GH_TOKEN"]
    if not re.fullmatch(r"[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+", repository):
        raise SystemExit("Expected a GitHub repository name.")
    if not re.fullmatch(r"(?:[0-9a-f]{40}|[0-9a-f]{64})", head):
        raise SystemExit("Expected the full analyzed commit ID.")
    deadline = time.monotonic() + 900
    while time.monotonic() < deadline:
        state = gate_state(fetch_checks(repository, head, token), head)
        if state == "success":
            print("Automatic SonarCloud quality gate passed for the exact commit.")
            return
        if state == "failure":
            raise SystemExit("Automatic SonarCloud quality gate did not pass.")
        print("Waiting for automatic SonarCloud analysis of the exact commit.", flush=True)
        time.sleep(20)
    raise SystemExit("No successful SonarCloud result. Enable Automatic Analysis and rerun CI.")


if __name__ == "__main__":
    main()
