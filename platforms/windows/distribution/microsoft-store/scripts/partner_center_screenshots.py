"""Stage reviewed desktop screenshots in an existing editable Partner Center draft."""

import argparse
import copy
import hashlib
import json
import os
from pathlib import Path
import re
import struct
import sys
import tempfile
import zipfile

from partner_center import PRODUCT, Store, StoreError

LOCALES = ("en-US", "de-DE", "fr-FR", "es-ES", "zh-CN")
IDENTITY = "Legends77.OTPHarbor"
PUBLISHER = "CN=84095A7C-6458-436E-ABF2-DC02311E25F9"
EDITABLE = "PendingCommit"
SCREENSHOT = "Screenshot"
UPLOAD = "PendingUpload"
DELETE = "PendingDelete"


def load_campaign(root):
    assets = root / "artifacts/marketing"
    manifest = json.loads((assets / "manifest.json").read_text(encoding="utf-8"))
    version = manifest["windowsStoreCampaign"]["version"]
    if not re.fullmatch(r"[0-9]+\.[0-9]+\.[0-9]+", version):
        raise StoreError("Invalid campaign version.")
    records = {entry["path"]: entry for entry in manifest["generated"]
               if entry["kind"] == "localized-windows-store-campaign"}
    result = {}
    for locale in LOCALES:
        result[locale] = {}
        order = manifest["storeCampaignOrder"][locale]
        if len(order) != 8:
            raise StoreError("Each selected listing needs the complete eight-image campaign.")
        for index, item in enumerate(order, 1):
            name = Path(item["path"]).name
            expected = f"store/windows/promotional/{locale}/{name}"
            if expected != item["path"] or not re.fullmatch(fr"{index:02d}-[a-z-]+\.png", name):
                raise StoreError("Unexpected screenshot path or order.")
            entry = records[expected]
            if entry["locale"] != locale or entry["version"] != version:
                raise StoreError("Screenshot metadata differs from the campaign.")
            staged = root / "platforms/windows/distribution/microsoft-store/screenshots" / locale / "marketing" / name
            if staged.stat().st_size > 50_000_000:
                raise StoreError("Screenshot exceeds the Store size limit.")
            image = staged.read_bytes()
            checksum = hashlib.sha256(image).hexdigest()
            if checksum != entry["sha256"] or image[:16] != b"\x89PNG\r\n\x1a\n\x00\x00\x00\rIHDR":
                raise StoreError("Local screenshot differs from the reviewed PNG.")
            width, height = struct.unpack(">II", image[16:24])
            if width < 1366 or height < 768 or not 1 <= len(item["caption"]) <= 200:
                raise StoreError("Screenshot dimensions or caption are outside Store requirements.")
            upload_name = f"otp-harbor-{version}-{locale.lower()}-{checksum[:16]}-{name}"
            result[locale][upload_name] = (image, item["caption"])
    return version, result


def assets_named(value, status):
    if isinstance(value, dict):
        if value.get("fileStatus") == status:
            yield value
        for child in value.values():
            yield from assets_named(child, status)
    elif isinstance(value, list):
        for child in value:
            yield from assets_named(child, status)


def base_listing(submission, locale):
    matches = [listing for key, listing in submission["listings"].items() if key.lower() == locale.lower()]
    if len(matches) != 1 or "baseListing" not in matches[0]:
        raise StoreError(f"The draft must already contain a listing for {locale}.")
    return matches[0]["baseListing"]


def replace_screenshots(draft, campaign, locales):
    changed = copy.deepcopy(draft)
    for locale in locales:
        assets = base_listing(changed, locale).setdefault("images", [])
        desired = campaign[locale]
        existing = [image for image in assets if image.get("imageType") == SCREENSHOT
                    and image.get("fileStatus") != DELETE]
        if [image.get("fileName") for image in existing] == list(desired) and all(
            image.get("description") == desired[image["fileName"]][1] for image in existing
        ):
            continue
        for image in existing:
            if image.get("fileStatus") != "Uploaded" or not image.get("id"):
                raise StoreError(f"{locale} has screenshot changes that require manual reconciliation.")
            image["fileStatus"] = DELETE
        assets.extend({"fileName": name, "fileStatus": UPLOAD, "imageType": SCREENSHOT, "description": caption}
                      for name, (_, caption) in desired.items())
    return changed


def pending_zip_files(draft, campaign):
    allowed = {}
    for locale, desired in campaign.items():
        try:
            assets = base_listing(draft, locale).get("images", [])
        except StoreError:
            continue
        for image in assets:
            name = image.get("fileName")
            if (image.get("imageType") == SCREENSHOT and image.get("fileStatus") == UPLOAD
                    and name in desired and image.get("description") == desired[name][1]):
                allowed[id(image)] = (name, desired[name][0])
    pending = tuple(assets_named(draft, UPLOAD))
    if any(id(item) not in allowed for item in pending):
        raise StoreError("The draft contains other pending uploads. Its shared upload ZIP is protected.")
    files = dict(allowed[id(item)] for item in pending)
    if len(files) != len(pending):
        raise StoreError("Duplicate pending screenshot upload path.")
    return files


def edit_state(submission):
    return {key: value for key, value in submission.items() if key not in ("fileUploadUrl", "statusDetails")}


def staged_state(submission, locales):
    state = copy.deepcopy(edit_state(submission))
    for locale in locales:
        for image in base_listing(state, locale).get("images", []):
            if image.get("imageType") == SCREENSHOT and image.get("fileStatus") == UPLOAD:
                image.pop("id", None)
    return state


def pending_draft_id(store):
    app = store.api("GET")
    if (app.get("id"), app.get("packageIdentityName"), app.get("publisherName")) != (PRODUCT, IDENTITY, PUBLISHER):
        raise StoreError("Partner Center application identity mismatch.")
    draft = (app.get("pendingApplicationSubmission") or {}).get("id")
    if draft is None:
        raise StoreError("OTP Harbor has no pending submission. Open or create a draft in Partner Center.")
    if not isinstance(draft, str) or not re.fullmatch(r"[0-9]+", draft):
        raise StoreError("Partner Center returned an invalid pending submission ID.")
    return draft


def editable_submission(store, submission_id):
    submission = store.api("GET", "/submissions/" + submission_id)
    if submission.get("id") != submission_id or submission.get("status") != EDITABLE:
        raise StoreError("The selected submission is not editable.")
    return submission


def stage(store, submission_id, campaign, locales):
    campaign = {locale: campaign[locale] for locale in locales}
    if pending_draft_id(store) != submission_id:
        raise StoreError("The explicit submission must be the pending draft.")
    route = "/submissions/" + submission_id
    initial = editable_submission(store, submission_id)
    changed = replace_screenshots(initial, campaign, locales)
    files = pending_zip_files(changed, campaign)
    if not files:
        return "The selected draft listings already contain this campaign."
    with tempfile.TemporaryDirectory(prefix="otp-store-screenshots-") as directory:
        archive = Path(directory) / "screenshots.zip"
        with zipfile.ZipFile(archive, "w", zipfile.ZIP_STORED) as output:
            for name, data in files.items():
                output.writestr(name, data)
        with zipfile.ZipFile(archive) as check:
            if check.testzip() is not None or any(check.read(name) != data for name, data in files.items()):
                raise StoreError("The screenshot upload archive failed verification.")

        if edit_state(store.api("GET", route)) != edit_state(initial):
            raise StoreError("The draft changed during preparation.")
        if edit_state(changed) != edit_state(initial):
            store.api("PUT", route, changed)
        configured = store.api("GET", route)
        if staged_state(configured, locales) != staged_state(changed, locales):
            raise StoreError("The Store returned unexpected draft changes. Upload stopped.")
        if pending_zip_files(configured, campaign) != files:
            raise StoreError("The configured draft has different pending files.")
        store.upload(configured["fileUploadUrl"], archive)
        if staged_state(store.api("GET", route), locales) != staged_state(configured, locales):
            raise StoreError("The uploaded ZIP was verified, but the draft changed afterward.")
    return f"Verified {len(files)} screenshot files in the upload ZIP for draft {submission_id}."


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--locale", choices=(*LOCALES, "all"), action="append")
    parser.add_argument("--draft", help="Existing pending submission ID")
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--apply", action="store_true", help="Stage the explicitly approved images in the selected draft")
    mode.add_argument("--show-draft", action="store_true", help="Print the editable Partner Center submission ID")
    args = parser.parse_args()
    if args.show_draft:
        if args.draft or args.locale:
            parser.error("--show-draft runs on its own.")
        store = Store(os.environ.get("STORE_TENANT_ID"), os.environ.get("STORE_CLIENT_ID"), os.environ.get("STORE_CLIENT_SECRET"))
        draft = pending_draft_id(store)
        editable_submission(store, draft)
        print(draft)
        return
    if not args.locale:
        parser.error("--locale is required to plan or apply a gallery.")
    locales = LOCALES if "all" in args.locale else tuple(dict.fromkeys(args.locale))
    if args.apply and not re.fullmatch(r"[0-9]+", args.draft or ""):
        parser.error("--apply requires the numeric submission ID. Run --show-draft to look it up.")
    root = next(p for p in Path(__file__).resolve().parents if (p / "OtpHarbor.sln").is_file())
    version, campaign = load_campaign(root)
    for locale in locales:
        print(f"{locale} · {version} · {len(campaign[locale])} desktop screenshots")
    if args.apply:
        store = Store(os.environ.get("STORE_TENANT_ID"), os.environ.get("STORE_CLIENT_ID"), os.environ.get("STORE_CLIENT_SECRET"))
        print(stage(store, args.draft, campaign, locales))
    else:
        print("Review plan only. No Partner Center request was made.")


if __name__ == "__main__":
    try:
        main()
    except (StoreError, OSError, ValueError, KeyError) as error:
        reason = str(error) if isinstance(error, StoreError) else type(error).__name__
        print(f"Screenshot preparation stopped: {reason}", file=sys.stderr)
        sys.exit(1)
