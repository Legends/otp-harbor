"""Verify the latest published Windows MSIX and optionally request protected Store submission."""

import argparse
import base64
import json
from pathlib import Path
import re
import shutil
import subprocess
import sys

ROOT = next(p for p in Path(__file__).resolve().parents if (p / "OtpHarbor.sln").is_file())
sys.path.insert(0, str(ROOT / "build/scripts/orchestration"))
from github_release import GitHub, paginated
from release_candidate import check_msix, sha256, verify_candidate
from release_plan import stable_tag
from store_monitor import REPOSITORY, latest_records


def latest_desktop(github):
    releases = {}
    for release in paginated(github, "releases"):
        if release["draft"] or release["prerelease"] or not release["published_at"]:
            continue
        try:
            family, version = stable_tag(release["tag_name"])
        except ValueError:
            continue
        if family == "desktop":
            if version in releases:
                raise ValueError("Multiple published releases claim the same desktop version.")
            releases[version] = release
    if not releases:
        raise ValueError("No published stable desktop release found.")
    release = releases[max(releases)]
    tag = release["tag_name"]
    # The publisher records the original approval identity on the desktop release.
    matches = re.findall(
        r"(?m)^Candidate `([1-9][0-9]*)-([1-9][0-9]*)` · source `([0-9a-f]{40})` · SHA-256 `([0-9a-f]{64})`\r?$",
        release["body"] or "",
    )
    if len(matches) != 1:
        raise ValueError(f"{tag} has no unique release candidate fingerprint.")
    run_id, attempt, source, digest = matches[0]
    if github.tagsource(tag) != source:
        raise ValueError("The published tag and candidate source differ.")
    run = github.api("GET", f"actions/runs/{run_id}")
    if (run["path"] != ".github/workflows/release.yml" or run["head_branch"] != "master"
            or run["head_sha"] != source or run["event"] != "workflow_dispatch"):
        raise ValueError("The candidate did not originate from the master release workflow.")
    jobs = github.api("GET", f"actions/runs/{run_id}/attempts/{attempt}/jobs?per_page=100")["jobs"]
    if not any(j["name"] == "publish_desktop / promote" and j["conclusion"] == "success" for j in jobs):
        raise ValueError("Desktop promotion was not successful for the recorded attempt.")
    name = f"release-candidate-{run_id}-{attempt}"
    artifacts = github.api("GET", f"actions/runs/{run_id}/artifacts?name={name}")["artifacts"]
    if (len(artifacts) != 1 or artifacts[0]["name"] != name or artifacts[0]["expired"]
            or artifacts[0]["workflow_run"]["id"] != int(run_id)):
        raise ValueError(f"The original candidate for {tag} is missing, expired or ambiguous.")
    return dict(tag=tag, source=source, run_id=run_id, attempt=attempt, digest=digest,
                artifact_id=str(artifacts[0]["id"]), name=name)


def verify_release(release, plan, digest):
    if (plan["sourceCommit"] != release["source"] or plan["desktopVersion"] != release["tag"][1:]
            or plan["workflowRunId"] != release["run_id"] or plan["workflowRunAttempt"] != release["attempt"]
            or digest != release["digest"] or plan["mode"] != "approval" or plan.get("prepareBridge")
            or not plan["productionEligible"] or "windows" not in plan["platforms"]):
        raise ValueError("Expected the latest published, approval-mode Windows candidate.")


def retain_package(release):
    directory = ROOT / "artifacts/windows/testing" / f"store-candidate-{release['run_id']}-{release['attempt']}"
    manifest = directory / "candidate.json"
    if not manifest.exists():
        subprocess.run(["gh", "run", "download", release["run_id"], "--repo", REPOSITORY,
                        "--name", release["name"], "--dir", str(directory)], check=True)
    payload = directory / "candidate-payload"
    candidate = json.loads(manifest.read_text(encoding="utf-8-sig"))
    verify_candidate(candidate, payload, release["digest"], manifest)
    verify_release(release, candidate["plan"], release["digest"])
    subprocess.run(["gh", "attestation", "verify", str(manifest), "--repo", REPOSITORY,
                    "--signer-workflow", f"{REPOSITORY}/.github/workflows/release.yml"], check=True)
    windows = [p for p in candidate["packages"] if p["platform"] == "windows"]
    if len(windows) != 1:
        raise ValueError("Expected exactly one Windows package in the candidate.")
    metadata = check_msix(payload, windows[0]["version"])
    destination = ROOT / "artifacts/windows/release" / release["tag"]
    store = payload / "store"
    if not destination.exists():
        destination.mkdir(parents=True)
        for name in (metadata["package"], "store-package.json", "SHA256SUMS"):
            shutil.copyfile(store / name, destination / name)
    subprocess.run(["pwsh", "-NoProfile", "-File", str(Path(__file__).with_name("Save-StoreReleaseArtifact.ps1")),
                    "-ReleaseTag", release["tag"], "-VerifyOnly", "-ArtifactDirectory", str(destination)], check=True)
    package = destination / metadata["package"]
    if not package.is_file() or sha256(package) != metadata["sha256"] or any(
        (destination / name).read_bytes() != (store / name).read_bytes() for name in ("store-package.json", "SHA256SUMS")
    ):
        raise ValueError("Local Store output differs from the original candidate.")
    return package


def request_submission(github, release):
    workflow = github.api("GET", "contents/.github/workflows/release-recovery.yml?ref=master")
    if b"store-latest" not in base64.b64decode(workflow["content"]):
        raise ValueError("The store-latest workflow must be deployed on master before submission.")
    environment = "environments/store-release"
    variables = {v["name"] for v in github.api("GET", environment + "/variables")["variables"]}
    secrets = {s["name"] for s in github.api("GET", environment + "/secrets")["secrets"]}
    missing = ({"STORE_TENANT_ID", "STORE_CLIENT_ID"} - variables) | ({"STORE_CLIENT_SECRET"} - secrets)
    if missing:
        raise ValueError("Configure store-release before submitting. Missing " + ", ".join(sorted(missing)))
    previous = latest_records().get(f"{release['run_id']}-{release['attempt']}")
    if previous:
        raise ValueError(f"Store state already exists for this release. Review run {previous[0]} and use its recovery evidence.")
    subprocess.run(["gh", "workflow", "run", "release-recovery.yml", "--repo", REPOSITORY, "--ref", "master",
                    "-f", "target=store-latest", "-f", f"original_run_id={release['run_id']}",
                    "-f", f"candidate_artifact_id={release['artifact_id']}", "-f", f"candidate_sha256={release['digest']}"],
                   check=True)
    print(f"Requested Store approval. Check https://github.com/{REPOSITORY}/actions/workflows/release-recovery.yml")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--submit", action="store_true", help="Request protected Store submission after verification")
    mode.add_argument("--verify-published", type=Path, help=argparse.SUPPRESS)
    args = parser.parse_args()
    github = GitHub(REPOSITORY)
    release = latest_desktop(github)
    if args.verify_published:
        candidate = json.loads(args.verify_published.read_text(encoding="utf-8-sig"))
        verify_release(release, candidate["plan"], sha256(args.verify_published))
        return
    package = retain_package(release)
    print(f"Verified {release['tag']} from run {release['run_id']}\n{package}")
    if args.submit:
        request_submission(github, release)
    else:
        print("Preview complete. Use --submit to request Store approval.")


if __name__ == "__main__":
    try:
        main()
    except (RuntimeError, KeyError, ValueError, OSError, subprocess.CalledProcessError) as error:
        sys.exit(f"Store request stopped. {error}")
