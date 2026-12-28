import argparse
import base64
import json
import re
import subprocess
from pathlib import Path
from xml.etree import ElementTree

from dependency_lock_update import SDK_PINS, fetch_sdk_metadata, sdk_pin_entries

ROOT = Path(__file__).resolve().parents[3]
STABLE_VERSION = re.compile(r"[0-9]+(?:\.[0-9]+){2,3}")
PACKAGE_VERSION = re.compile(r"[0-9]+(?:\.[0-9]+){1,3}(?:[-+][0-9A-Za-z.+-]+)?")
FLATPAK_ARCHES = {"x86_64": "linux-x64", "aarch64": "linux-arm64"}


def verify_flatpak_runtime_packs(feed, release):
    for arch, rid in FLATPAK_ARCHES.items():
        sources = {
            entry["dest-filename"] for entry in feed
            if arch in entry.get("only-arches", FLATPAK_ARCHES)
        }
        for component, package in (("runtime", "microsoft.netcore.app"), ("aspnetcore-runtime", "microsoft.aspnetcore.app")):
            version = release[component]["version"]
            archive = f"{package}.runtime.{rid}.{version}.nupkg"
            if archive not in sources:
                raise ValueError(f"Regenerate the offline Flatpak feed for {archive} ({arch}).")


def verify(repo: Path, verify_sdk: bool = False) -> None:
    sdk = json.loads((repo / "global.json").read_text(encoding="utf-8-sig"))["sdk"]
    if not STABLE_VERSION.fullmatch(sdk["version"]) or sdk.get("rollForward") != "disable" or sdk.get("allowPrerelease") is not False:
        raise ValueError("global.json must pin an exact stable .NET SDK.")

    for rid in ("linux-x64", "linux-arm64"):
        pin = repo / f"build/scripts/common/{rid}-sdk.sha512"
        digest, archive = pin.read_text(encoding="utf-8").split()
        if not re.fullmatch(r"[a-f0-9]{128}", digest) or archive != f"dotnet-sdk-{sdk['version']}-{rid}.tar.gz":
            raise ValueError(f"{pin.name} must pin the SDK in global.json.")
    release = None
    if verify_sdk:
        metadata = fetch_sdk_metadata(sdk["version"])
        for expected in sdk_pin_entries(sdk["version"], metadata, SDK_PINS):
            pinned = (repo / expected["path"]).read_text(encoding="utf-8").split()
            official = base64.b64decode(expected["contents"]).decode("ascii").split()
            if pinned != official:
                raise ValueError(f"{expected['path']} does not match Microsoft's SDK checksum.")
        release = next(
            item for item in metadata["releases"]
            if any(candidate["version"] == sdk["version"] for candidate in item["sdks"])
        )

    android = json.loads((repo / "build/scripts/common/toolchain.json").read_text(encoding="utf-8"))["android"]
    if not android["java"].isdigit() or any(not STABLE_VERSION.fullmatch(android[name]) for name in ("workload", "ndk", "dotnetPack")):
        raise ValueError("build/scripts/common/toolchain.json must pin Java, NDK, workload and Android pack versions.")

    central = ElementTree.parse(repo / "Directory.Packages.props").getroot()
    versions = {
        (item.get("Include"), item.get("Version"))
        for item in central.findall(".//PackageVersion")
    }
    if central.findtext(".//ManagePackageVersionsCentrally") != "true":
        raise ValueError("NuGet Central Package Management must be enabled.")
    if any(not name or not PACKAGE_VERSION.fullmatch(version or "") for name, version in versions):
        raise ValueError("Directory.Packages.props must contain exact package versions.")

    projects = subprocess.check_output(
        ["git", "ls-files", "-z", "--", "*.csproj"], cwd=repo, text=True, encoding="utf-8"
    )
    central_names = {name.lower() for name, _ in versions}
    for relative in filter(None, projects.split("\0")):
        project = ElementTree.parse(repo / relative)
        for reference in project.findall(".//PackageReference"):
            name = reference.get("Include")
            if name and (name.lower() not in central_names or reference.get("Version") or reference.get("VersionOverride")
                         or reference.find("Version") is not None or reference.find("VersionOverride") is not None):
                raise ValueError(f"{relative} must get {name}'s version from Directory.Packages.props.")
        for framework in project.findall(".//TargetFramework"):
            if not (framework.text or "").startswith("$(OtpHarbor"):
                raise ValueError(f"{relative} must use a target framework from Directory.Build.props.")

    feed = json.loads((repo / "platforms/linux/packaging/flatpak/nuget-sources.json").read_text(encoding="utf-8"))
    flatpak_archives = {item["dest-filename"] for item in feed}
    if any(not re.fullmatch(r"[a-f0-9]{128}", item["sha512"]) for item in feed):
        raise ValueError("The offline Flatpak feed must pin every archive checksum.")
    if release is not None:
        verify_flatpak_runtime_packs(feed, release)
    for name, version in versions:
        if name in {"Avalonia.Desktop", "Avalonia.Wayland", "OpenCvSharp4", "OpenCvSharp4.official.runtime.linux-x64"}:
            if f"{name.lower()}.{version}.nupkg" not in flatpak_archives:
                raise ValueError(f"Regenerate the offline Flatpak feed for {name} {version}.")

    for workflow in (repo / ".github/workflows").glob("*.yml"):
        source = workflow.read_text(encoding="utf-8")
        if re.search(r"(?m)^\s*dotnet-version:|dotnet workload install android --version \d", source):
            raise ValueError(f"{workflow.name} must provision .NET and Android from the shared pins.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description="Check application version and dependency pins.")
    parser.add_argument("--verify-sdk", action="store_true", help="Compare SDK checksums to Microsoft release metadata.")
    try:
        verify(ROOT, parser.parse_args().verify_sdk)
    except (OSError, ValueError, KeyError) as error:
        raise SystemExit(str(error))
    print("Version definitions and offline pins are consistent.")
