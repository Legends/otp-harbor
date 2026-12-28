"""Preview the next version using the current checkout and its local tags."""

import argparse
import json
from pathlib import Path
import subprocess
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent))
from release_plan import PLATFORMS, resolve_version


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("platform", choices=("windows", "linux", "android"))
    parser.add_argument("channel")
    parser.add_argument("version")
    args = parser.parse_args()
    if args.channel not in PLATFORMS[args.platform]["channels"]:
        parser.error(f"{args.channel} is unavailable for {args.platform}.")

    family = "android" if args.platform == "android" else "desktop"
    try:
        source = subprocess.check_output(["git", "rev-parse", "HEAD"], text=True).strip()
        tags = subprocess.check_output(["git", "tag", "--list"], text=True).splitlines()
        version = resolve_version(args.version, family, tags)
    except ValueError as error:
        parser.error(str(error))
    except subprocess.CalledProcessError as error:
        return error.returncode
    except FileNotFoundError:
        parser.error("Git is required on PATH.")

    print(json.dumps({
        "sourceCommit": source,
        "platform": args.platform,
        "channel": args.channel,
        "previewVersion": version,
        "versionBasis": "local tags only",
        "productionEligible": False,
    }, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
