"""Writes the GitHub release body for NvidiaControlPanelDotNET (same layout as TrayAppDotNET releases)."""

import argparse
import html
import json
import subprocess


def run(*args: str) -> str:
    return subprocess.run(args, check=True, capture_output=True, text=True, encoding="utf-8").stdout


def commits(repo: str, previous_tag: str, target: str) -> list[str]:
    rev_range = f"{previous_tag}..{target}" if previous_tag else target
    lines = run("git", "log", "--no-merges", "--format=%H%x1f%s", rev_range).splitlines()
    items = []
    for line in lines:
        sha, subject = line.split("\x1f", 1)
        items.append(
            f'  <li><a href="https://github.com/{repo}/commit/{sha}"><code>{sha[:7]}</code></a> '
            f"{html.escape(subject)}</li>"
        )
    return items or ["  <li>No commits.</li>"]


def pull_requests(repo: str, previous_tag: str, target: str) -> list[str]:
    rev_range = f"{previous_tag}..{target}" if previous_tag else target
    in_range = set(run("git", "rev-list", rev_range).split())
    merged = json.loads(
        run("gh", "pr", "list", "--repo", repo, "--state", "merged", "--limit", "200",
            "--json", "number,title,url,mergeCommit")
    )
    return [
        f"- [#{pr['number']}]({pr['url']}) {pr['title']}"
        for pr in merged
        if pr.get("mergeCommit") and pr["mergeCommit"]["oid"] in in_range
    ] or ["- No pull requests found."]


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--repo", required=True)
    parser.add_argument("--app", required=True)
    parser.add_argument("--version", required=True)
    parser.add_argument("--target", required=True)
    parser.add_argument("--previous-tag", default="")
    parser.add_argument("--assets", required=True, help="Comma-separated asset file names.")
    parser.add_argument("--output", required=True)
    args = parser.parse_args()

    table = ["| App | Version | Asset | Commit Hash |", "| --- | --- | --- | --- |"]
    table += [f"| {args.app} | {args.version} | `{asset}` | `{args.target}` |" for asset in args.assets.split(",")]

    heading = f"Commits since {args.previous_tag}" if args.previous_tag else "Commits"
    body = "\n".join(
        [
            "This release is auto-generated. The following artifacts have been compiled against Windows 11 as "
            "self-contained single-file applications",
            "",
            "## Version Info",
            "",
            *table,
            "",
            "## Pull Requests",
            "",
            *pull_requests(args.repo, args.previous_tag, args.target),
            "",
            f"## {heading}",
            "",
            f"<div><b>{args.app}</b></div>",
            "<ul>",
            *commits(args.repo, args.previous_tag, args.target),
            "</ul>",
            "",
        ]
    )
    with open(args.output, "w", encoding="utf-8", newline="\n") as f:
        f.write(body)


if __name__ == "__main__":
    main()
