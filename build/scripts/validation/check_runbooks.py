"""Check local Markdown links and repository command paths in operations runbooks."""

import os
import re
import subprocess
from pathlib import Path
from urllib.parse import unquote, urlsplit


ROOT = Path(__file__).resolve().parents[3]
LINK = re.compile(r"\]\((<[^>]+>|[^()\s]+)\)")
HEADING = re.compile(r"^ {0,3}#{1,6}\s+(.+?)\s*#*\s*$")
COMMAND = re.compile(
    r"(?<![\w/\\$])(?:\.[/\\])?((?:build|platforms|marketing|site|testing|tests|tools|src)"
    r"[/\\][\w./\\-]+\.(?:ps1|py|sh|csproj))\b|(?<!\.)\.[/\\]([\w-]+\.ps1)\b"
)
FENCE = re.compile(r"^ {0,3}(`{3,}|~{3,})")


def headings(document):
    seen = set()
    fence = None
    for line in document.splitlines():
        marker = FENCE.match(line)
        if marker:
            char = marker[1][0]
            if fence is None or fence == char:
                fence = char if fence is None else None
            continue
        heading = HEADING.match(line)
        if fence or not heading:
            continue
        title = re.sub(r"\[([^]]+)\]\([^)]+\)", r"\1", heading[1]).lower()
        anchor = re.sub(r"[^\w -]", "", title).replace(" ", "-")
        unique = anchor
        suffix = 1
        while unique in seen:
            unique = f"{anchor}-{suffix}"
            suffix += 1
        seen.add(unique)
    return seen


def exists_with_case(target):
    if not target.exists():
        return False
    return all(
        entry.name in {child.name for child in entry.parent.iterdir()}
        for entry in (target, *target.parents)
        if entry.is_relative_to(ROOT) and entry != ROOT
    )


def check_document(path):
    document = path.read_text(encoding="utf-8-sig")
    fence = None
    for number, line in enumerate(document.splitlines(), start=1):
        marker = FENCE.match(line)
        if marker:
            char = marker[1][0]
            if fence is None or fence == char:
                fence = char if fence is None else None
            continue
        if not fence:
            for match in LINK.finditer(line):
                url = urlsplit(match[1].strip("<>"))
                if url.scheme or url.netloc:
                    continue
                target = path if not url.path else Path(os.path.abspath(path.parent / unquote(url.path)))
                if not target.resolve().is_relative_to(ROOT) or not exists_with_case(target):
                    yield number, f"invalid local link {match[1]}"
                    continue
                if url.fragment and target.suffix.lower() == ".md":
                    slug = unquote(url.fragment)
                    target_text = target.read_text(encoding="utf-8-sig")
                    if slug not in headings(target_text) and not re.search(
                        rf"""\b(?:id|name)=["']{re.escape(slug)}["']""", target_text
                    ):
                        yield number, f"missing Markdown anchor {match[1]}"
        for match in COMMAND.finditer(line):
            reference = (match[1] or match[2]).replace("\\", "/")
            if not exists_with_case(ROOT / reference):
                yield number, f"invalid repository command path {reference}"


def main():
    paths = subprocess.check_output(
        ["git", "ls-files", "-z", "--deduplicate", "--cached", "--others", "--exclude-standard",
         "--", "RUNBOOK.md", "*/RUNBOOK.md", "docs/operations/*.md"],
        cwd=ROOT,
    ).decode().split("\0")
    runbooks = [ROOT / path for path in paths if path]
    root_runbook = ROOT / "RUNBOOK.md"
    if root_runbook not in runbooks or not root_runbook.is_file():
        print("RUNBOOK.md is missing.")
        return 1
    errors = 0
    for path in runbooks:
        if not path.is_file():
            print(f"{path.relative_to(ROOT)} is missing.")
            errors += 1
            continue
        for line, message in check_document(path):
            print(f"{path.relative_to(ROOT)}:{line}: {message}")
            errors += 1
    if not errors:
        print(f"Verified links and command paths in {len(runbooks)} runbooks.")
    return bool(errors)


if __name__ == "__main__":
    raise SystemExit(main())
