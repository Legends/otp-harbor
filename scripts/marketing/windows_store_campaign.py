"""Copy reviewed Windows Store artwork into the canonical gallery."""

import hashlib
import re
import shutil
from pathlib import Path

from PIL import Image

VERSION = "3.0.11"
CAPTURE_ROOT = Path("source/desktop") / f"store-v{VERSION}"
OUTPUT_ROOT = Path("store/windows/promotional")
MANDARIN_ROOT = OUTPUT_ROOT / "mandarin"
ARTWORK_ROOT = Path("packaging/windows-store/assets/source")
THEME_VIEWS = ("accounts-light", "accounts-dark")
STATUS = "branded Store candidate; review required"
SCREEN_NAMES = (
    "01-light-dark.png",
    "02-account-import.png",
    "03-backup.png",
    "04-icon-pack-builder.png",
    "05-settings.png",
    "06-groups-favorites.png",
    "07-app-lock.png",
    "08-keyboard-shortcuts.png",
)
CAPTIONS = {
    "en-US": (
        "Light or dark", "Bring your accounts", "Back up on your terms", "Customize account icons",
        "Settings that fit your workflow", "Groups and favorites", "Choose how you unlock", "Keyboard shortcuts",
    ),
    "de-DE": (
        "Hell oder dunkel", "Nimm deine Konten mit", "Backups nach deinen Regeln",
        "Konto-Icons anpassen. Für Icons Dritter gelten deren Lizenzen, Markenrechte und Nutzungsbedingungen. Du bist für die rechtmäßige Nutzung verantwortlich.",
        "Einstellungen für deinen Alltag", "Gruppen und Favoriten", "So entsperrst du die App", "Tastenkürzel",
    ),
    "fr-FR": (
        "Clair ou sombre", "Importez vos comptes", "Sauvegardez à votre façon",
        "Personnalisez vos icônes. Les icônes tierces gardent leurs licences, droits de marque et conditions d’utilisation. Leur utilisation conforme vous incombe.",
        "Des paramètres à votre façon", "Groupes et favoris", "Choisissez votre mode d’accès", "Raccourcis clavier",
    ),
    "es-ES": (
        "Claro u oscuro", "Trae tus cuentas", "Copias a tu manera",
        "Personaliza los iconos. Los iconos de terceros conservan sus licencias, derechos de marca y condiciones de uso. Su uso conforme es tu responsabilidad.",
        "Ajustes a tu medida", "Grupos y favoritos", "Elige cómo desbloquear", "Atajos de teclado",
    ),
}


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def artwork_path(culture, filename):
    return ARTWORK_ROOT / f"{culture}-campaign" / filename


def approved_gallery(root):
    repository = root.parents[1]
    references = {}
    for culture, captions in CAPTIONS.items():
        for filename, caption in zip(SCREEN_NAMES, captions, strict=True):
            if len(caption) > 200:
                raise ValueError(f"Store caption exceeds 200 characters: {culture}/{filename}")
            source_path = artwork_path(culture, filename)
            source = repository / source_path
            if source.stat().st_size > 50_000_000:
                raise ValueError(f"Desktop Store PNG exceeds the size limit: {source}")
            with Image.open(source) as image:
                if image.format != "PNG" or image.mode != "RGB" or image.width < 1366 or image.height < 768:
                    raise ValueError(f"Expected a desktop Store PNG: {source}")
                width, height = image.size
                image.verify()
            sha256 = digest(source)
            relative = (OUTPUT_ROOT / culture / filename).as_posix()
            entry = {
                "path": relative, "sha256": sha256, "kind": "localized-windows-store-campaign",
                "platform": "desktop", "locale": culture, "version": VERSION,
                "width": width, "height": height,
                "sourceSha256": [sha256], "artwork": {"path": source_path.as_posix(), "sha256": sha256},
                "appCapturePlacements": [], "visualKind": "promotional-illustration",
            }
            if culture != "en-US":
                reference_hash, reference_size = references[filename]
                if sha256 == reference_hash or (width, height) != reference_size:
                    raise ValueError(f"Expected a localized PNG at the English reference size: {source}")
                entry["sourceSha256"].append(reference_hash)
                entry["referenceArtwork"] = {
                    "path": artwork_path("en-US", filename).as_posix(),
                    "sha256": reference_hash,
                }
            else:
                references[filename] = (sha256, (width, height))
            yield source, entry, {"path": relative, "caption": caption, "status": STATUS}


def import_native_captures(root, manifest, capture_dir, source_commit):
    captures = {entry["path"]: entry for entry in manifest["captures"]
                if not Path(entry["path"]).is_relative_to(CAPTURE_ROOT)}
    for culture in CAPTIONS:
        for view in THEME_VIEWS:
            source = capture_dir / culture / f"{view}.png"
            relative = CAPTURE_ROOT / culture / source.name
            with Image.open(source) as image:
                assert_capture(image, source)
                captures[relative.as_posix()] = {
                    "path": relative.as_posix(), "platform": "desktop", "locale": culture,
                    "version": VERSION, "sourceCommit": source_commit,
                    "method": "headless production Avalonia window; synthetic data; native alpha",
                    "width": image.width, "height": image.height, "sha256": digest(source),
                }
            target = root / relative
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(source, target)
    manifest["captures"] = sorted(captures.values(), key=lambda entry: entry["path"])


def generate(root, manifest, source_commit=None, capture_dir=None):
    if capture_dir is not None and not re.fullmatch(r"[a-f0-9]{40}", source_commit or ""):
        raise ValueError("Provide the Git source commit when importing fresh Avalonia captures.")
    plan = list(approved_gallery(root))
    if capture_dir is not None:
        import_native_captures(root, manifest, capture_dir, source_commit)

    generated = [entry for entry in manifest["generated"]
                 if entry["kind"] != "localized-windows-store-campaign"]
    order = {culture: [] for culture in CAPTIONS}
    for source, entry, item in plan:
        destination = root / entry["path"]
        destination.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(source, destination)
        generated.append(entry)
        order[entry["locale"]].append(item)

    for culture in order:
        for previous in (root / OUTPUT_ROOT / culture).glob("*.png"):
            if previous.name not in SCREEN_NAMES:
                previous.unlink()
    manifest["generated"] = sorted(generated, key=lambda entry: entry["path"])
    manifest["storeCampaignOrder"] = order
    previous_commit = manifest.get("windowsStoreCampaign", {}).get("sourceCommit")
    manifest["windowsStoreCampaign"] = {"version": VERSION, "sourceCommit": source_commit or previous_commit}


def assert_capture(image, path):
    if image.format != "PNG" or image.mode != "RGBA":
        raise ValueError(f"Native alpha PNG capture required: {path}")
    corners = ((0, 0), (0, image.height - 1), (image.width - 1, 0), (image.width - 1, image.height - 1))
    if any(image.getpixel(point)[3] != 0 for point in corners):
        raise ValueError(f"Non-transparent window corner: {path}")
    if image.getpixel((image.width // 2, image.height // 2))[3] != 255:
        raise ValueError(f"Empty window center: {path}")


def validate(root, manifest):
    assert manifest["windowsStoreCampaign"]["version"] == VERSION
    outputs = {entry["path"]: entry for entry in manifest["generated"]}
    expected_order = {culture: [] for culture in CAPTIONS}
    for _, entry, item in approved_gallery(root):
        expected_order[entry["locale"]].append(item)
        assert outputs[item["path"]] == entry
        assert digest(root / item["path"]) == entry["sha256"]
    assert manifest["storeCampaignOrder"] == expected_order
    for culture in CAPTIONS:
        directory = root / OUTPUT_ROOT / culture
        assert {file.name for file in directory.glob("*.png")} == set(SCREEN_NAMES)
    mandarin = {path: entry for path, entry in outputs.items()
                if Path(path).parent == MANDARIN_ROOT}
    assert set(mandarin) == {(MANDARIN_ROOT / name).as_posix() for name in SCREEN_NAMES}
    for path, entry in mandarin.items():
        assert entry["kind"] == "mandarin-windows-store-promotion" and entry["locale"] == "zh-CN"
        assert entry["visualKind"] == "promotional-illustration"
        with Image.open(root / path) as image:
            assert image.format == "PNG" and image.mode == "RGB"
            assert image.size == (entry["width"], entry["height"]) == (1672, 941)
            image.verify()
