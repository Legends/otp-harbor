"""Export and verify the zh-CN marketing artwork from existing project assets."""

import argparse
import json
import shutil
from dataclasses import dataclass
from functools import lru_cache
from pathlib import Path

from PIL import Image, ImageChops, ImageDraw, ImageFont, ImageOps
import zxingcpp

from marketing_environment import require_pinned_dependencies
from windows_store_campaign import CAPTIONS, OUTPUT_ROOT, SCREEN_NAMES, artwork_path, digest


ROOT = Path(__file__).resolve().parents[2]
MARKETING = ROOT / 'artifacts/marketing'
LOCALE = 'zh-CN'
WEBSITE = MARKETING / f'website/{LOCALE}'
ANDROID_STORE = MARKETING / f'store/android/{LOCALE}'
FASTLANE = ROOT / f'fastlane/metadata/android/{LOCALE}/images'
ANDROID_PACKAGING = ROOT / f'packaging/android/marketing/{LOCALE}'
ONBOARDING = ROOT / 'OtpHarbor.UI.Avalonia.Shared/Assets/Onboarding'
ICON = ROOT / 'OtpHarbor.UI.Avalonia.Desktop/Assets/Icons/app-1024.png'
WINDOWS_ARTWORK = (ROOT / artwork_path(LOCALE, SCREEN_NAMES[0])).parent
ENGLISH_WINDOWS_ARTWORK = MARKETING / OUTPUT_ROOT / 'en-US'
ANDROID_BACKGROUND = ROOT / 'packaging/android/marketing/source/android-marketing-background.png'
ANDROID_CAPTURE = MARKETING / 'website/optimized/android'
ANDROID_QR = MARKETING / 'website/optimized/composites/android'
DEMO_QR_URL = 'https://github.com/Legends/otp-harbor'
WINDOWS_SIZE = (1672, 941)
WEBSITE_SIZE = (1920, 1080)
PHONE_SIZE = (1080, 1920)
FEATURE_SIZE = (1024, 500)

# Text-only bounds in the 1672 × 941 English campaign masters.
WINDOWS_TEXT_REGIONS = {
    '01-light-dark.png': ((508, 96, 1164, 184), (530, 184, 1142, 228)),
    '02-account-import.png': (
        (96, 252, 600, 432), (96, 452, 596, 696), (794, 216, 900, 286), (794, 670, 900, 742),
    ),
    '03-backup.png': (
        (64, 254, 588, 450), (64, 450, 588, 614), (960, 172, 1244, 216), (672, 546, 834, 580),
        (990, 466, 1156, 538), (1300, 516, 1558, 558), (1350, 554, 1508, 584), (958, 676, 1252, 722),
    ),
    '04-icon-pack-builder.png': (
        (76, 244, 632, 410), (78, 420, 622, 554), (740, 198, 954, 238), (780, 270, 940, 308),
        (780, 350, 940, 388), (780, 432, 940, 474), (780, 512, 940, 552), (906, 656, 1002, 692),
        (522, 750, 1122, 800),
    ),
    '05-settings.png': (
        (62, 220, 598, 376), (68, 384, 586, 556), (738, 158, 872, 196), (738, 194, 882, 268),
        (976, 300, 1072, 324), (1312, 300, 1438, 324), (1070, 384, 1134, 416), (1412, 384, 1470, 416),
        (742, 404, 922, 468), (742, 466, 924, 520), (742, 606, 916, 668), (742, 672, 936, 726),
    ),
    '06-groups-favorites.png': ((92, 264, 646, 466), (92, 480, 648, 672)),
    '07-app-lock.png': (
        (108, 234, 706, 436), (118, 438, 670, 664), (928, 308, 1260, 362), (914, 394, 1270, 432),
        (970, 464, 1214, 496), (1024, 678, 1166, 722), (1224, 672, 1358, 730),
    ),
    '08-keyboard-shortcuts.png': (
        (62, 196, 500, 280), (62, 284, 502, 376), (66, 392, 512, 488), (1200, 114, 1568, 154),
        (1200, 214, 1590, 254), (1200, 314, 1564, 354), (1200, 412, 1570, 452), (848, 516, 902, 556),
        (1200, 492, 1596, 568), (1200, 614, 1578, 658), (1200, 702, 1594, 780),
    ),
}


@dataclass(frozen=True)
class Card:
    title: str
    lines: tuple[str, ...]
    images: tuple[Path, ...] = ()
    preview_label: str = '应用界面示意（英文）'


ANDROID_CARDS = (
    ('account-list', 'account-list', '账户列表', ('在一个列表中查看验证码，', '用搜索和收藏快速找到常用账户。')),
    ('settings', 'settings', '个性化设置', ('选择浅色或深色外观，', '按习惯设置应用锁定和其他选项。')),
    ('qr-scanning', 'scanner', '扫描二维码', ('扫描账户二维码，', '也支持认证器迁移二维码。')),
    ('backup-restore', 'settings', '备份与恢复', ('创建受密码保护的加密备份，', '需要时恢复或迁移账户。')),
)


@dataclass(frozen=True)
class Export:
    path: Path
    size: tuple[int, int]
    card: Card
    sources: tuple[Path, ...]
    mirrors: tuple[Path, ...] = ()


def exports():
    for name, caption in zip(SCREEN_NAMES, CAPTIONS[LOCALE], strict=True):
        artwork = WINDOWS_ARTWORK / name
        card = Card(caption.partition('。')[0], ())
        yield Export(artwork, WINDOWS_SIZE, card, (ENGLISH_WINDOWS_ARTWORK / name,))
        yield Export(WEBSITE / 'windows' / Path(name).with_suffix('.webp'), WINDOWS_SIZE, card, (artwork,))
    for theme_index, theme in enumerate(('dark', 'light')):
        for index, (screen, capture, title, lines) in enumerate(ANDROID_CARDS, 1):
            source = ANDROID_CAPTURE / theme / f'{capture}.png'
            card = Card(title, lines, (source,))
            website_card = card
            if screen == 'qr-scanning':
                qr_demo = ANDROID_QR / theme / 'scanner-project-repo-qr.png'
                website_card = Card(title, lines, (qr_demo,), '项目主页示例码 · 应用界面为英文')
            elif screen == 'backup-restore':
                illustration = ONBOARDING / f'mobile-move-accounts-{theme}.png'
                website_card = Card(title, lines, (illustration,), '功能示意')
            filename = f'{4 * theme_index + index:02d}-{theme}-{screen}.png'
            website = WEBSITE / 'android' / filename
            yield Export(website, WEBSITE_SIZE, website_card, (ANDROID_BACKGROUND, ICON, *website_card.images),
                         (ANDROID_PACKAGING / filename,))
            if screen != 'backup-restore':
                phone = f'{3 * theme_index + index:02d}-{theme}-{capture}-1080x1920.png'
                yield Export(ANDROID_STORE / 'phoneScreenshots' / phone, PHONE_SIZE, card, (ICON, source),
                             (FASTLANE / 'phoneScreenshots' / phone,))
    card = Card('本地双重验证', ('加密保存账户，随时查看验证码。',),
                (ANDROID_CAPTURE / 'dark/account-list.png',))
    yield Export(ANDROID_STORE / 'featureGraphic.png', FEATURE_SIZE, card,
                 (ANDROID_BACKGROUND, ICON, *card.images), (FASTLANE / 'featureGraphic.png',))
    yield Export(MARKETING / 'store/android/icon.png', (512, 512), Card('OTP Harbor', ()),
                 (ICON,), (FASTLANE / 'icon.png',))


@lru_cache(maxsize=None)
def font(path, size):
    return ImageFont.truetype(str(path), size)


def insert(canvas, path, bounds, frame=False):
    x, y, width, height = bounds
    with Image.open(path) as original:
        art = ImageOps.contain(original.convert('RGBA'), (width, height), Image.Resampling.LANCZOS)
    left = x + (width - art.width) // 2
    top = y + (height - art.height) // 2
    if frame:
        draw = ImageDraw.Draw(canvas)
        draw.rounded_rectangle((left - 10, top - 10, left + art.width + 10, top + art.height + 10),
                               radius=14, fill='#0B1631', outline='#5AB8EB', width=2)
    canvas.paste(art, (left, top), art)


def render_card(export, regular, bold):
    width, height = export.size
    phone = export.size == PHONE_SIZE
    feature = export.size == FEATURE_SIZE
    unit = height / 941
    if phone:
        canvas = Image.new('RGB', export.size, '#0B1731')
    else:
        with Image.open(export.sources[0]) as background:
            canvas = ImageOps.fit(background.convert('RGB'), export.size, Image.Resampling.LANCZOS)
        shade = Image.new('RGBA', export.size, (3, 10, 28, 0))
        mask = Image.new('L', (width, 1))
        mask.putdata([round(205 * max(0, min(1, (width * .71 - x) / (width * .4)))) for x in range(width)])
        shade.putalpha(mask.resize(export.size))
        canvas.paste(shade, (0, 0), shade)

    def text(x, y, value, size, color, weight=regular):
        draw.text((x, y), value, font=font(weight, round(size * unit)), fill=color, anchor='lt')

    card = export.card
    draw = ImageDraw.Draw(canvas)
    left = round(94 * unit) if not phone else 84
    logo_y = round(88 * unit) if not phone else 70
    logo_size = round(66 * unit) if not phone else 72
    insert(canvas, ICON, (left, logo_y, logo_size, logo_size))
    text(left + logo_size + round(16 * unit), logo_y + round(18 * unit), 'OTP Harbor', 29 if not phone else 21, '#DCEBFF', bold)
    title_y = 198 if phone else round((285 if feature else 294) * unit)
    text(left, title_y, card.title, 39 if phone else 70, '#FFFFFF', bold)
    body_y = title_y + (106 if phone else round(104 * unit))
    line_height = 51 if phone else round(49 * unit)
    body_font = 17 if phone else 30
    for index, line in enumerate(card.lines):
        if line:
            text(left, body_y + index * line_height, line, body_font, '#CDE0F7')

    if phone:
        insert(canvas, card.images[0], (100, 435, 880, 1355), frame=True)
        text(left, 1830, card.preview_label, 13, '#B3CDE9')
    else:
        art_left = round(width * .46)
        art_width = width - art_left - left
        art_top = round(height * .095)
        art_height = round(height * .78)
        pane_width = art_width // len(card.images)
        for index, asset in enumerate(card.images):
            insert(canvas, asset, (art_left + index * pane_width + 13, art_top, pane_width - 26, art_height),
                   frame=card.preview_label != '功能示意')
        text(art_left + 12, round(height * .91), card.preview_label, 22, '#D0E6FF')
    return canvas


def relative(path):
    return path.relative_to(ROOT).as_posix()


def validate_windows_artwork(image, source, regions):
    with Image.open(source) as reference:
        if reference.mode != 'RGB' or reference.size != image.size:
            raise ValueError(f'Unexpected English reference format or size: {source}')
        changes = ImageChops.difference(image, reference)
    if not changes.getbbox():
        raise ValueError(f'No translated artwork for {source.name}')
    for region in regions:
        changes.paste((0, 0, 0), region)
    if changes.getbbox():
        raise ValueError(f'Localized artwork changed pixels outside the text areas: {source.name}')


def records():
    for export in exports():
        with Image.open(export.path) as image:
            expected_format = 'WEBP' if export.path.suffix == '.webp' else 'PNG'
            mode = 'RGBA' if export.path.name == 'icon.png' else 'RGB'
            if image.size != export.size or image.format != expected_format or image.mode != mode or image.getexif():
                raise ValueError(f'Unexpected format or size: {export.path}')
            image.load()
            if export.path.parent == WINDOWS_ARTWORK:
                validate_windows_artwork(image, export.sources[0], WINDOWS_TEXT_REGIONS[export.path.name])
            if export.path.parent == WEBSITE / 'android' and export.path.stem.endswith('-qr-scanning'):
                if [qr.text for qr in zxingcpp.read_barcodes(image)] != [DEMO_QR_URL]:
                    raise ValueError(f'Unexpected website demo QR: {export.path}')
        if export.path.suffix == '.webp':
            with Image.open(export.path) as web, Image.open(export.sources[0]) as artwork:
                if web.tobytes() != artwork.tobytes():
                    raise ValueError(f'Website export changed the artwork: {export.path}')
        sha256 = digest(export.path)
        for mirror in export.mirrors:
            if digest(mirror) != sha256:
                raise ValueError(f'Localized marketing mirror changed: {mirror}')
        yield {'path': relative(export.path), 'sha256': sha256, 'locale': LOCALE,
               'width': export.size[0], 'height': export.size[1], 'caption': export.card.title,
               'sources': {relative(path): digest(path) for path in export.sources},
               'mirrors': [relative(mirror) for mirror in export.mirrors]}


def validate(manifest):
    if list(records()) != manifest['mandarinMarketing']:
        raise ValueError('Mandarin artwork or source provenance differs from the marketing manifest.')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--font', type=Path, default=Path('C:/Windows/Fonts/msyh.ttc'))
    parser.add_argument('--bold-font', type=Path, default=Path('C:/Windows/Fonts/msyhbd.ttc'))
    parser.add_argument('--validate', action='store_true', help='Verify committed outputs without rendering fonts.')
    args = parser.parse_args()
    require_pinned_dependencies()
    manifest_path = MARKETING / 'manifest.json'
    manifest = json.loads(manifest_path.read_text(encoding='utf-8'))
    if not args.validate:
        for export in exports():
            export.path.parent.mkdir(parents=True, exist_ok=True)
            if export.path.suffix == '.webp':
                with Image.open(export.sources[0]) as artwork:
                    artwork.save(export.path, lossless=True, method=6)
            elif export.path.parent != WINDOWS_ARTWORK and export.path.name != 'icon.png':
                render_card(export, args.font, args.bold_font).save(export.path, optimize=True)
            for mirror in export.mirrors:
                mirror.parent.mkdir(parents=True, exist_ok=True)
                shutil.copyfile(export.path, mirror)
        manifest['mandarinMarketing'] = list(records())
        manifest_path.write_text(json.dumps(manifest, indent=2) + '\n', encoding='utf-8')
    validate(manifest)
    print(f"Validated {len(manifest['mandarinMarketing'])} Mandarin marketing exports and sources.")


if __name__ == '__main__':
    main()
