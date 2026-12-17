"""Check SDK and release payload runtimes against Microsoft's security servicing history."""

import argparse
import json
from pathlib import Path
import re
import subprocess
import tarfile
import urllib.request
import zipfile


REPO = Path(__file__).resolve().parents[2]
APP = "TOTP.UI.Avalonia.Desktop"
RUNTIME_CONFIG = f"{APP}.runtimeconfig.json"
DEPS = f"{APP}.deps.json"
METADATA_LIMIT = 4 * 1024 * 1024
ANDROID_RIDS = ("android-arm64", "android-x64")
STABLE_VERSION = re.compile(r"(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)")


def version(value):
    if not isinstance(value, str) or not STABLE_VERSION.fullmatch(value):
        raise ValueError(f"Expected a stable three-part .NET version, got {value!r}.")
    return tuple(map(int, value.split(".")))


def check_version(value, minimum, label):
    actual = version(value)
    if actual[:2] != minimum[:2] or actual < minimum:
        minimum_text = ".".join(map(str, minimum))
        raise ValueError(f"{label} uses runtime {value}. Update to .NET {minimum_text} or later in that channel.")
    print(f"{label}: .NET {value} satisfies the security runtime baseline.")


def security_policy(metadata, sdk):
    channel = version(sdk)[:2]
    releases = metadata["releases"]
    minimum = max(version(release["runtime"]["version"]) for release in releases
                  if release["security"] is True and STABLE_VERSION.fullmatch(release["runtime"]["version"]))
    if minimum[:2] != channel:
        raise ValueError("Microsoft release metadata does not match the pinned SDK channel.")
    matches = [
        release["runtime"]["version"] for release in releases
        if any(item.get("version") == sdk for item in [release.get("sdk", {}), *release.get("sdks", [])])
    ]
    if len(matches) != 1:
        raise ValueError(f"Microsoft release metadata does not uniquely identify SDK {sdk}.")
    check_version(matches[0], minimum, f"SDK {sdk}")
    return minimum


def parse_desktop_payload(documents, rid, minimum, label):
    frameworks = documents[RUNTIME_CONFIG]["runtimeOptions"]["includedFrameworks"]
    (value,) = [item["version"] for item in frameworks if item["name"] == "Microsoft.NETCore.App"]
    prefix = f"runtimepack.Microsoft.NETCore.App.Runtime.{rid}/"
    packs = [item for item in documents[DEPS]["libraries"] if item.startswith(prefix)]
    if packs != [prefix + value]:
        raise ValueError(f"{label} has inconsistent bundled runtime metadata for {rid}.")
    check_version(value, minimum, label)


def read_tar_documents(archive, prefix):
    wanted = {prefix + name: name for name in (RUNTIME_CONFIG, DEPS)}
    documents = {}
    for member in archive:
        name = wanted.get(member.name.removeprefix("./"))
        if name is None:
            continue
        if name in documents or not member.isfile() or member.size > METADATA_LIMIT:
            raise ValueError(f"Invalid or duplicate package metadata: {name}.")
        with archive.extractfile(member) as stream:
            documents[name] = json.load(stream)
    return documents


def package_documents(path):
    if path.suffix in (".zip", ".msix"):
        with zipfile.ZipFile(path) as archive:
            documents = {}
            for name in (RUNTIME_CONFIG, DEPS):
                (member,) = [item for item in archive.infolist() if item.filename == name]
                if member.file_size > METADATA_LIMIT:
                    raise ValueError(f"Package metadata exceeds size limit: {name}.")
                documents[name] = json.loads(archive.read(member))
            return documents
    if path.name.endswith(".tar.gz"):
        with tarfile.open(path, "r:gz") as archive:
            return read_tar_documents(archive, "")
    if path.suffix == ".deb":
        with subprocess.Popen(["dpkg-deb", "--fsys-tarfile", str(path.resolve())], stdout=subprocess.PIPE) as process:
            try:
                with tarfile.open(fileobj=process.stdout, mode="r|") as archive:
                    documents = read_tar_documents(archive, "opt/totp-manager/")
                while process.stdout.read(1024 * 1024):
                    pass
            finally:
                process.stdout.close()
            if process.wait() != 0:
                raise ValueError(f"Could not read the Debian package {path.name}.")
            return documents
    raise ValueError(f"Unsupported release package: {path.name}.")


def check_android(assets, minimum):
    downloads = [item for framework in assets["project"]["frameworks"].values()
                 for item in framework.get("downloadDependencies", [])]
    for rid in ANDROID_RIDS:
        pack = f"Microsoft.NETCore.App.Runtime.NativeAOT.{rid}"
        if not any(target.endswith("/" + rid) for target in assets["targets"]):
            raise ValueError(f"Android restore has no target for {rid}.")
        (constraint,) = [item["version"] for item in downloads if item["name"] == pack]
        match = re.fullmatch(r"\[([0-9.]+), \1\]", constraint)
        if not match:
            raise ValueError(f"Expected an exactly resolved NativeAOT runtime for {rid}.")
        check_version(match[1], minimum, pack)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    modes = parser.add_mutually_exclusive_group(required=True)
    modes.add_argument("--sdk", action="store_true", help="Check the SDK's paired runtime before building.")
    modes.add_argument("--packages", nargs="+", type=Path, help="Verify final desktop package files.")
    modes.add_argument("--android-assets", type=Path, help="Verify both NativeAOT runtime packs from project.assets.json.")
    parser.add_argument("--rid", choices=("win-x64", "linux-x64"))
    args = parser.parse_args()
    if bool(args.packages) != bool(args.rid):
        parser.error("--packages and --rid must be supplied together.")

    try:
        sdk = json.loads((REPO / "global.json").read_text(encoding="utf-8-sig"))["sdk"]["version"]
        major, minor, _ = version(sdk)
        url = f"https://builds.dotnet.microsoft.com/dotnet/release-metadata/{major}.{minor}/releases.json"
        with urllib.request.urlopen(url, timeout=30) as response:
            minimum = security_policy(json.load(response), sdk)
        for path in args.packages or []:
            parse_desktop_payload(package_documents(path), args.rid, minimum, path.name)
        if args.android_assets:
            check_android(json.loads(args.android_assets.read_text(encoding="utf-8-sig")), minimum)
    except (OSError, KeyError, TypeError, ValueError, tarfile.TarError, zipfile.BadZipFile) as error:
        parser.exit(1, f".NET runtime security check failed: {error}\n")


if __name__ == "__main__":
    main()
