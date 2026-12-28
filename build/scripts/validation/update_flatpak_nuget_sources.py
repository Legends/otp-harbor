"""Refresh both Linux architecture feeds from the pinned SDK's restored graphs."""

import argparse
import base64
import json
import os
import subprocess
import sys
import tempfile
from pathlib import Path


ROOT = Path(__file__).resolve().parents[3]
PROJECT = "src/ui/OtpHarbor.UI.Avalonia.Desktop/OtpHarbor.UI.Avalonia.Desktop.csproj"
ARCHITECTURES = {"x86_64": "linux-x64", "aarch64": "linux-arm64"}


def sources_from_graphs(graphs):
    packages = {}
    for arch, assets in graphs:
        graph = json.loads(assets.read_text(encoding="utf-8"))
        wanted = {
            name.lower() for target in graph["targets"].values()
            for name, metadata in target.items() if metadata["type"] == "package"
        }
        for framework in graph["project"]["frameworks"].values():
            for entry in framework.get("downloadDependencies", []):
                versions = {value.strip() for value in entry["version"][1:-1].split(",")}
                if len(versions) != 1 or not entry["version"].startswith("[") or not entry["version"].endswith("]"):
                    raise ValueError(f"{entry['name']} must resolve to one runtime package version.")
                wanted.add(f"{entry['name'].lower()}/{versions.pop()}")
        for package in wanted:
            name, version = package.split("/")
            archive = f"{name}.{version}.nupkg"
            candidates = (Path(folder) / package / f"{archive}.sha512" for folder in graph["packageFolders"])
            pin = next((path for path in candidates if path.is_file()), None)
            if not pin:
                raise ValueError(f"NuGet checksum unavailable for {archive}.")
            digest = base64.b64decode(pin.read_text().strip(), validate=True).hex()
            previous, architectures = packages.setdefault((name, version), (digest, set()))
            if len(digest) != 128 or digest != previous:
                raise ValueError(f"Conflicting NuGet checksum for {archive}.")
            architectures.add(arch)

    sources = []
    for (name, version), (digest, architectures) in sorted(packages.items()):
        filename = f"{name}.{version}.nupkg"
        source = {
            "type": "file",
            "url": f"https://api.nuget.org/v3-flatcontainer/{name}/{version}/{filename}",
            "sha512": digest,
            "dest": "nuget-sources",
            "dest-filename": filename,
        }
        if architectures != ARCHITECTURES.keys():
            source["only-arches"] = sorted(architectures)
        sources.append(source)
    return sources


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    if sys.platform != "linux":
        parser.error("Restore the Flatpak dependency graphs on Linux.")
    sdk = subprocess.check_output(
        ["bash", "build/scripts/common/resolve-linux-sdk.sh"], cwd=ROOT, text=True
    ).strip()
    with tempfile.TemporaryDirectory() as output:
        graphs = []
        for arch, rid in ARCHITECTURES.items():
            artifacts = Path(output) / rid
            subprocess.run(
                [str(Path(sdk) / "dotnet"), "restore", PROJECT, f"-p:RuntimeIdentifier={rid}",
                 "-p:Configuration=Release", "-p:SelfContained=true", "--configfile", "NuGet.config",
                 "--artifacts-path", str(artifacts), "--disable-parallel"],
                cwd=ROOT, check=True,
            )
            files = sorted((artifacts / "obj").rglob("project.assets.json"))
            if not files:
                raise SystemExit(f"Restore produced no dependency graph for {rid}.")
            graphs.extend((arch, file) for file in files)
        source_text = json.dumps(sources_from_graphs(graphs), indent=4) + "\n"
    destination = ROOT / "platforms/linux/packaging/flatpak/nuget-sources.json"
    if args.check:
        if destination.read_text(encoding="utf-8") != source_text:
            raise SystemExit("The Flatpak feed is stale. Run this command without --check to refresh it.")
        return
    with tempfile.NamedTemporaryFile(mode="w", encoding="utf-8", dir=destination.parent, delete=False) as pending:
        pending.write(source_text)
    os.replace(pending.name, destination)


if __name__ == "__main__":
    main()
