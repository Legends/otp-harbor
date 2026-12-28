"""Verify the settings shipped in the portable tarball without extracting it."""
import json
import sys
import tarfile


def verify(path, public_key):
    with tarfile.open(path, "r:gz") as archive:
        settings = None
        found = False
        for member in archive:
            if member.name not in ("appsettings.json", "./appsettings.json"):
                continue
            if found or not member.isfile() or not 0 < member.size <= 65536:
                raise ValueError("Invalid portable update configuration entry.")
            found = True
            with archive.extractfile(member) as stream:
                settings = json.load(stream)["AutoUpdate"]
    expected = {
        "Enabled": True, "DistributionMode": "direct", "Channel": "stable", "PublicKey": public_key,
        "AppcastUrl": "https://github.com/Legends/otp-harbor/releases/latest/download/appcast-v3.xml",
    }
    if not isinstance(settings, dict) or type(settings.get("Enabled")) is not bool or any(
        settings.get(name) != value for name, value in expected.items()
    ):
        raise ValueError("Portable archive does not ship the reviewed replacement trust configuration.")


if __name__ == "__main__":
    verify(sys.argv[1], sys.argv[2])
