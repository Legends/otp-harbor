"""Refresh verified dependency locks and Linux SDK pins on the original Dependabot PR."""

import argparse
import base64
import binascii
import json
import os
from pathlib import Path
import re
import subprocess
import urllib.parse
import urllib.request


PROJECT_DIRECTORY = r"(?:src/(?:shared|platforms|ui|components)|tests)/OtpHarbor\.[A-Za-z0-9.]+"
LOCK = re.compile(PROJECT_DIRECTORY + r"/packages(?:\.(?:store-win-x64|nativeaot))?\.lock\.json")
PROJECT = re.compile(PROJECT_DIRECTORY + r"/OtpHarbor\.[A-Za-z0-9.]+\.csproj")
SDK_ARCHES = ("linux-x64", "linux-arm64")
SDK_PINS = {f"build/scripts/common/{rid}-sdk.sha512" for rid in SDK_ARCHES}
BRANCH = re.compile(r"dependabot/(?:nuget|dotnet[-_]sdk)/[A-Za-z0-9._/-]+")
OID = re.compile(r"[a-f0-9]{40}")
MAX_LOCK_BYTES = 2 * 1024 * 1024
MAX_ARTIFACT_BYTES = 32 * 1024 * 1024
CREATE_COMMIT = """
mutation($input: CreateCommitOnBranchInput!) {
  createCommitOnBranch(input: $input) { commit { oid url } }
}
"""


def api(endpoint):
    return json.loads(subprocess.check_output(["gh", "api", endpoint], text=True, encoding="utf-8"))


def git_names(root, *arguments):
    return {os.fsdecode(name) for name in subprocess.check_output(
        ["git", "-C", str(root), *arguments, "-z"],
    ).split(b"\0") if name}


def validate_pull(pull, repository):
    head = pull["head"]
    base = pull["base"]
    if (pull["state"] != "open" or pull["user"]["login"] != "dependabot[bot]"
            or base["ref"] != "master" or base["repo"]["full_name"].casefold() != repository.casefold()
            or head["repo"]["full_name"].casefold() != repository.casefold()
            or not BRANCH.fullmatch(head["ref"]) or not OID.fullmatch(head["sha"])):
        raise ValueError("Lock refresh requires an open same-repository Dependabot dependency PR to master.")
    return {"number": pull["number"], "branch": head["ref"], "head": head["sha"]}


def validate_changes(files, expected_count):
    if not files or len(files) != expected_count:
        raise ValueError("Could not verify every changed PR file.")
    for file in files:
        path = file["filename"]
        if file["status"] != "modified" or not (
            LOCK.fullmatch(path) or PROJECT.fullmatch(path)
            or path in {"global.json", "Directory.Packages.props"} | SDK_PINS
        ):
            raise ValueError(f"This PR requires manual review of changes to {path}.")


def collect(root):
    changed = git_names(root, "diff", "--name-only", "HEAD")
    tracked = git_names(root, "ls-files")
    new_locks = {name for name in git_names(root, "ls-files", "--others", "--exclude-standard") if LOCK.fullmatch(name)}
    if new_locks:
        raise ValueError(f"The dependency graph needs new lock files reviewed by a maintainer: {', '.join(sorted(new_locks))}.")
    entries = []
    for path in sorted(changed):
        file = root / path
        if not LOCK.fullmatch(path) or path not in tracked or not file.is_file() or file.is_symlink():
            raise ValueError(f"Lock refresh changed an unexpected path: {path}.")
        contents = file.read_bytes()
        entries.append({"path": path, "contents": base64.b64encode(contents).decode("ascii")})
    return entries


def validate_entries(entries, tracked):
    if not isinstance(entries, list) or len(entries) > len(tracked):
        raise ValueError("Invalid lock update artifact.")
    seen = set()
    for entry in entries:
        path = entry["path"]
        if not LOCK.fullmatch(path) or path not in tracked or path in seen:
            raise ValueError(f"Unexpected or duplicate lock update path: {path}.")
        seen.add(path)
        if len(entry["contents"]) > (MAX_LOCK_BYTES + 2) // 3 * 4:
            raise ValueError(f"Lock update is too large: {path}.")
        document = json.loads(base64.b64decode(entry["contents"], validate=True).decode("utf-8-sig"))
        if (not isinstance(document, dict) or type(document.get("version")) is not int
                or document["version"] not in (1, 2) or not isinstance(document.get("dependencies"), dict)
                or not document["dependencies"]):
            raise ValueError(f"Invalid NuGet lock data at {path}.")
    return entries


def resolve_pull(args):
    number = args.number
    if not number:
        owner = args.repository.split("/")[0]
        query = urllib.parse.urlencode({"state": "open", "base": "master", "head": f"{owner}:{args.branch}"})
        (summary,) = api(f"repos/{args.repository}/pulls?{query}")
        number = summary["number"]
    pull = api(f"repos/{args.repository}/pulls/{number}")
    identity = validate_pull(pull, args.repository)
    if args.expected_head and args.expected_head != identity["head"]:
        raise ValueError("The PR head moved. Use the workflow run for the current commit.")
    commit = api(f"repos/{args.repository}/commits/{identity['head']}")
    if ((commit.get("author") or {}).get("login") != "dependabot[bot]"
            or commit["commit"]["verification"]["verified"] is not True):
        raise ValueError("The current PR head is not a verified Dependabot commit.")
    files = api(f"repos/{args.repository}/pulls/{identity['number']}/files?per_page=100")
    validate_changes(files, pull["changed_files"])
    with Path(os.environ["GITHUB_OUTPUT"]).open("a", encoding="utf-8") as output:
        for key, value in identity.items():
            print(f"{key}={value}", file=output)


def sdk_pin_entries(version, metadata, tracked):
    entries = []
    for rid in SDK_ARCHES:
        path = f"build/scripts/common/{rid}-sdk.sha512"
        archive = f"dotnet-sdk-{version}-{rid}.tar.gz"
        url = f"https://builds.dotnet.microsoft.com/dotnet/Sdk/{version}/{archive}"
        digests = {
            entry["hash"].lower()
            for release in metadata["releases"]
            for sdk in release["sdks"]
            if sdk["version"] == version
            for entry in sdk["files"]
            if entry["rid"] == rid and entry["url"] == url
        }
        if path not in tracked or len(digests) != 1 or not re.fullmatch(r"[a-f0-9]{128}", next(iter(digests), "")):
            raise ValueError(f"No verified Microsoft SDK archive for {rid} at {version}.")
        content = f"{digests.pop()}  {archive}\n"
        entries.append({"path": path, "contents": base64.b64encode(content.encode("ascii")).decode("ascii")})
    return entries


def fetch_sdk_metadata(version):
    if not re.fullmatch(r"[0-9]+\.[0-9]+\.[0-9]{3}", version):
        raise ValueError("An exact stable .NET SDK version is required.")
    channel = version.rsplit(".", 1)[0]
    url = f"https://builds.dotnet.microsoft.com/dotnet/release-metadata/{channel}/releases.json"
    with urllib.request.urlopen(url, timeout=30) as response:
        return json.load(response)


def fetch_sdk_pins(version, tracked):
    return sdk_pin_entries(version, fetch_sdk_metadata(version), tracked)


def publish(args):
    if args.artifact.stat().st_size > MAX_ARTIFACT_BYTES:
        raise ValueError("Lock update artifact exceeds the size limit.")
    tracked = git_names(args.root, "ls-files")
    entries = validate_entries(json.loads(args.artifact.read_text(encoding="utf-8")), tracked)
    current = validate_pull(api(f"repos/{args.repository}/pulls/{args.number}"), args.repository)
    if current["head"] != args.expected_head or current["branch"] != args.branch:
        raise ValueError("The PR head moved. Refusing to apply lock files generated for an older revision.")
    if current["branch"].startswith(("dependabot/dotnet-sdk/", "dependabot/dotnet_sdk/")):
        snapshot = api(f"repos/{args.repository}/contents/global.json?ref={current['head']}")
        version = json.loads(base64.b64decode(snapshot["content"]).decode("utf-8-sig"))["sdk"]["version"]
        entries.extend(fetch_sdk_pins(version, tracked))
    if not entries:
        print("The dependency PR already contains the required locks.")
        return
    request = {
        "query": CREATE_COMMIT,
        "variables": {"input": {
            "branch": {"repositoryNameWithOwner": args.repository, "branchName": current["branch"]},
            "expectedHeadOid": current["head"],
            "message": {"headline": "Refresh verified dependency pins"},
            "fileChanges": {"additions": entries},
        }},
    }
    result = json.loads(subprocess.check_output(
        ["gh", "api", "graphql", "--input", "-"], input=json.dumps(request), encoding="utf-8",
    ))
    print(result["data"]["createCommitOnBranch"]["commit"]["url"])


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=("resolve", "collect", "publish"))
    parser.add_argument("--repository", default="Legends/otp-harbor")
    parser.add_argument("--number", type=int)
    parser.add_argument("--branch")
    parser.add_argument("--expected-head")
    parser.add_argument("--root", type=Path, default=Path.cwd())
    parser.add_argument("--artifact", type=Path)
    args = parser.parse_args()
    try:
        if args.action == "resolve":
            resolve_pull(args)
        elif args.action == "collect":
            args.artifact.write_text(json.dumps(collect(args.root)), encoding="utf-8")
        else:
            publish(args)
    except (OSError, KeyError, TypeError, ValueError, binascii.Error, subprocess.CalledProcessError) as error:
        parser.exit(1, f"Dependency lock update failed: {error}\n")


if __name__ == "__main__":
    main()
