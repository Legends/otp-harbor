# Canonical v3 marketing assets

This directory owns **source captures**, generated comparisons, website derivatives, Store screenshots, and the fictional Debug-only dataset. `staging/` is excluded from Git. Do not copy old campaign artwork into `source/`: it predates the fictional-only policy.

## Current status

The 26-account dataset and 26 original geometric icons are generated and the `.otphicons` pack passes the app's format-v3 importer. The account names are fictional candidates, **not trademark-cleared names**. A preliminary exact-name web search found several collisions in the initial dataset, so it was replaced; see [TRADEMARK_REVIEW.md](TRADEMARK_REVIEW.md). A human must review each revised name and icon against likely marks before public use. The user supplied live-app captures; the canonical source tree now contains matching Light and Dark account lists for both platforms with the revised fictional names. Empty account-editor screens retain the app's ordinary issuer-placeholder examples, as explicitly accepted by the user; no screenshot uses a real service as a demo account or icon. The Windows Store candidates include plain screenshots and eight branded images per campaign locale. Store publication remains subject to visual, legal, and Store acceptance review.

## Prepare the demo apps

1. Run `./scripts/marketing/Prepare-DemoData.ps1`. This regenerates `demo-data/otp-harbor-demo-accounts.json`, `demo-data/otp-harbor-demo-icons.otphicons`, and the 512-pixel original icon masters deterministically. Python 3 and the pinned Pillow dependency in `scripts/marketing/requirements.txt` are required. Every account uses an `example.com` identity and a deterministic synthetic secret. The JSON is **only for disposable Debug vaults**; never ship it with a production package.
2. Verify that the Windows process comes from `artifacts/windows/testing/avalonia-windows-debug/`, is unlocked, and is the intended disposable demo instance. The existing desktop vault path is shared with other local builds; do **not** run the reset script against a normal vault. `./scripts/testing/windows/Clear-DesktopDevelopmentAccounts.ps1` creates an encrypted recovery snapshot and requires confirmation. The separate Debug CLI accepts `--debug-import-accounts <json>` and `--debug-import-icon-pack <otphicons>` after reset.
3. Verify the ADB serial and that `io.github.legends.otpharbor.debug` is installed and unlocked. `./scripts/testing/android/Clear-AndroidDevelopmentAccounts.ps1 -Device <serial>` creates an encrypted recovery snapshot and requires confirmation. The Android Debug receiver accepts `IMPORT_ACCOUNTS` and `IMPORT_ICON_PACK` from files under the app's private cache. Install a Debug build with `-p:EnableMarketingCapture=true` to allow ADB screen capture; Release builds reject that flag. Never use `pm clear` on a production package.
4. Check the account count is 26 and every issuer resolves to a distinct demo icon on **both** apps before any capture. Select Light and Dark explicitly. Keep account ordering the same on both platforms. Remove temporary JSON copies from Android cache after import.

## Capture and generate

The user will take the screenshots directly on both apps. Save each screenshot to a local PNG or JPEG and import it with, for example, `./scripts/marketing/Import-MarketingCapture.ps1 -Source C:\path\to\desktop-light.png -Platform desktop -Theme light -Screen account-list -Replace`. Use `-Platform android` for Android images. The import re-encodes pixels losslessly as PNG to strip EXIF and other identifying metadata without upscaling, checks for blank images, and records a hash of both the source and canonical file. `-Replace` is required to replace an existing capture. Inspect the image before importing: the script cannot detect personal information, notifications, real logos, or secrets.

For Desktop, capture the fixed-width Windows Debug application at its native size and at 100% display scale; do not enlarge the app or upscale its pixels to meet Store dimensions. The generator handles the Store canvas separately. For Android, use the installed Debug app on the designated phone and retain its full native resolution. Show the same 26 account names and icons in the same order, scroll the main list to the top, close Windows Hello or biometric prompts, and select the matching Light or Dark theme inside the app. Capture the Light and Dark account lists first. Then capture account editing, search, appearance, backups and other actually implemented screens in each theme; keep scanner views free of real QR payloads. Name `-Screen` values consistently, such as `account-list`, `account-editor`, `search`, `appearance`, and `backup`. Keep each platform's captures at matching dimensions and content. Linux uses the shared desktop UI, but any Linux-specific visual claim needs a Linux capture.

The existing `Capture-Desktop.ps1` and `Capture-Android.ps1` remain available as optional reproducible app capture tools. They are not required when the user supplies screenshots. After import, run `./scripts/marketing/Generate-MarketingAssets.ps1` and `./scripts/marketing/Validate-MarketingAssets.ps1`.

`source/desktop/{light,dark}/` and `source/android/{light,dark}/` contain the source UI captures. The manifest distinguishes live-app captures from the isolated production Data & backup renders with synthetic state. `composites/` contains theme comparisons, scanner QR overlays, and transparent Windows Security prompt cutouts. `store/windows/screenshots/` contains genuine comparison candidates. For captures below Store dimensions, the generator centers native app pixels on a neutral frame and records the bounds and source crop.

`store/windows/promotional/<culture>/` contains the branded campaign. The eight English illustrations use the supplied 1672 × 941 originals. The German, French, Spanish, and Simplified Chinese variants follow the same order. The manifest records each localized image and its English reference by hash. `store/android/` contains eight website campaign images, six phone screenshots, the feature graphic, and the high-resolution icon. The website generator crops Android system bars, places the app captures in phone frames, and adds a labeled concept illustration to the Backup and Restore card. Validation checks source and output hashes, crops, frame placements, capture pixels, and QR decoding.

## Mandarin marketing artwork (`zh-CN`)

| Destination | Files |
| --- | --- |
| Microsoft Store | [Eight promotional PNGs](../../packaging/windows-store/screenshots/zh-CN/marketing/) and captions in `storeCampaignOrder.zh-CN` |
| Website and social previews | [Eight Windows WebPs](website/zh-CN/windows/) and [eight Android PNGs](website/zh-CN/android/) |
| Google Play and F-Droid-compatible tooling | [Six phone PNGs, a feature graphic, and the app icon](../../fastlane/metadata/android/zh-CN/images/) |

The Windows cards use the eight `en-US` promotional cards as masters. Their Chinese headlines, captions, and promotional diagram labels occupy the original text areas. The app previews and artwork outside those areas retain their original pixels. The Android cards use English app previews with fictional data and Chinese preview labels. The app icon is language-neutral. The website files are candidates for the separate website publication review, and live listings need their own approval.

Run `python scripts/marketing/mandarin_marketing.py` with the pinned marketing dependencies and Microsoft YaHei fonts to rebuild the Android artwork, lossless Windows WebPs, and their inventory. The reviewed Windows PNG masters are under `packaging/windows-store/assets/source/zh-CN-campaign/`. Run the Store-only generator and sync to copy those masters into the Store folders. Validation compares the PNGs against the English references outside the localized text areas. [Microsoft Store listing guide](../../packaging/windows-store/STORE_LISTING.md)

Run `./scripts/marketing/Create-RequestedComposites.ps1` to recreate the four scanner composites and two transparent prompt cutouts. The QR generator encodes exactly `https://legends.github.io/otp-harbor/` and decodes all four results as a check. These are **designed composites**, not genuine camera views or Store screenshots. The transparent cutouts preserve the original Windows Security prompt pixels, while removing the surrounding loading window. The full resolution source stays under `source/`. The Desktop scanner displays a third-party authenticator name, and the Windows Security prompt carries OS branding; both conflict with the fictional-only marketing rule and are **review-only assets**, excluded from published galleries. The Android scanner composites also need manual review before use.

The website gallery opens with the eight English Windows Store illustrations in submission order, beginning with the Light and Dark comparison. `Generate-WebsiteShowcase.py` derives previews and pixel-identical full-size WebPs from those illustrations. On Android it builds four cards per theme from the app captures. The account list, Settings, and scanner were refreshed from a Debug build running with synthetic data on an isolated Android 14 emulator. The Android scanner marketing cards identify the overlaid demonstration code with a `GITHUB DEMO QR` badge. Android also retains the theme selector.

Pages loads `website/gallery.json` and the optimized gallery images only after `manifest.json` says `approved for website publication`. The desktop hero shows the original English light and dark demo captures side by side. Social metadata uses the Store Light and Dark artwork. The published AppStream screenshot URL remains available for earlier release tags.

For a private approval preview, run `./scripts/marketing/Publish-LocalPreview.ps1`. It validates the assets, assembles the same static site into ignored `artifacts/website/`, includes the candidate gallery locally, and starts a server bound to `127.0.0.1:8765`. Review both `http://127.0.0.1:8765/` and `http://127.0.0.1:8765/android/`. The Android page defaults to genuine Dark captures, with a Light switch and keyboard-accessible enlarged viewing. This local preview does not alter the public Pages approval gate or publish any release.

Microsoft's [MSIX screenshot requirements](https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/screenshots-and-images) require PNG, at least 1366 × 768 pixels for Desktop, and at most 50 MB. Up to ten Desktop images are supported. `storeCampaignOrder` lists the branded gallery candidates by locale. The campaign uses promotional illustrations and includes third-party marks that need usage-rights review before public distribution. The separate `storeUploadOrder` contains conservative gallery candidates: main Light, main Dark, settings Light, settings Dark and account actions. Their app UI was not enlarged, repainted or replaced; a neutral frame brings each file to the size minimum. Captions must be 200 characters or less. The optional `store/windows/icons/otp-harbor-tile-300.png` is generated from the application's 1024-pixel original icon, with its source path and hash recorded in the manifest. Submit nothing without explicit authorization.

## Refreshing desktop Settings captures

Keep `source/desktop/{light,dark}/settings.png` for the genuine desktop capture set.
The Data & backup sources are isolated renders of the production SettingsWindow
with synthetic services, recorded explicitly in the manifest; they are not live-app captures.
To reproduce them without accessing a vault or launching the desktop app:

```powershell
$env:OTP_HARBOR_MARKETING_OUTPUT = Join-Path $PWD '.codex/data-backup-captures'
dotnet test OtpHarbor.Tests.Avalonia.Headless/OtpHarbor.Tests.Avalonia.Headless.csproj -c Release --filter 'FullyQualifiedName~DataBackupMarketingView'
Remove-Item Env:OTP_HARBOR_MARKETING_OUTPUT
```

Review the outputs before replacing the canonical sources and retain their render
method in the capture manifest. Update the reviewed Windows Store artwork source to
change the desktop campaign shown in the website gallery.

Create an isolated environment once using the same pinned dependencies as CI:

```powershell
python -m venv "$env:LOCALAPPDATA/OTP-Harbor/marketing-venv"
& "$env:LOCALAPPDATA/OTP-Harbor/marketing-venv/Scripts/python.exe" -m pip install -r scripts/marketing/requirements.txt
```

After replacing the two canonical Settings captures, run from the repository root:

```powershell
./scripts/marketing/Refresh-DesktopMarketing.ps1 -SettingsCornerRadius 45 -PythonExecutable "$env:LOCALAPPDATA/OTP-Harbor/marketing-venv/Scripts/python.exe"
```

The supplied 2250 × 1630 Settings captures use a 45 physical-pixel corner radius
(18 logical pixels at 250% scaling). Use the actual radius when capture scaling
changes. Cleanup changes only alpha outside the rounded outline: image dimensions
and every RGB pixel remain intact. Existing transparency survives subsequent
website and Store compositing. The script records source hashes, regenerates
derivatives/previews, validates native-pixel preservation and provenance, and
syncs the localized campaigns into the local Partner Center submission
tree. It resets publication review; it does not publish, submit, restart the app,
or touch a vault. Omit `-SettingsCornerRadius` when captures already have correct
transparency. The canonical sources remain reusable for other layouts.

`Capture-Desktop.ps1` already captures a running published Debug demo app and
requires `-ConfirmedSyntheticData`. The lower-level
`scripts/assets/Capture-WindowsStoreScreenshot.ps1` also supports `-WindowName`
to target an open Settings window. These tools capture the currently selected
view; they do not navigate tabs. Existing Avalonia headless tests already select
Settings tabs, change themes, and render the actual controls with isolated fake
services. That is the best seam for a future opt-in batch exporter of every tab:
it can render without a live vault or moving the user's mouse. Such renders must
be identified as test-data captures and reviewed before Store use. For the current
gallery, refreshing the two sources and running the command above avoids that
extra capture maintenance entirely. Desktop refresh passes `--platform desktop`
to website generation so Android images remain byte-for-byte unchanged, and to
validation so desktop pixels are reconstructed while hashes, dependencies and
gallery references are still checked across the full manifest. The default
validator without this flag continues to reconstruct all platforms.

## Pre-publication gate

The refreshed Desktop scanner slide (`07-qr-import.png`) shows the supplied
1400 × 1050 live-app captures side by side in Light and Dark. All four campaign
locales label both themes and identify the QR as a website example. The generated
code fits inside the captured scan target; the composite preserves the original
window pixels outside that rectangle. The two website cards use the same capture
pair with the separately labeled repository QR. Neither demo QR holds an account
or an OTP seed.

### Website preview delivery

`python scripts/marketing/Generate-WebsiteShowcase.py --previews-only` derives 1200 × 675
quality-95 WebP previews from the existing reviewed 1920 × 1080 campaign PNGs.
It never rewrites canonical captures or full-resolution
frames. A normal generator run also creates these delivery assets. Both modes record
hashes/provenance in the manifest and reset publication approval for human review.

The README reuses the four existing Desktop and Android account-list captures.
Its HTML tables supply padding and a `#F3F4F5` CSS background where inline styles
are supported. GitHub sanitizes those styles and uses its own themed table
background and spacing. No separate bordered screenshot files are generated.

Gallery schema version 2 separates `preview` and `full` assets. Cards and the
Android hero use 1200 × 675 previews. The desktop hero uses 760 × 1286 native
captures and limits each to 360 CSS pixels so neither is upscaled at 2× display
density. The 16 full-size images are lossless
WebPs in `website/optimized/zoom/`, with the source PNGs alongside them. Desktop
uses the native 1672 × 941 Store artwork. Android frames are rendered at up to
3840 × 2160, with the original capture size limiting the scale of the app UI.
`Generate-WebsiteShowcase.py --lossless-fulls-only` derives these delivery assets
from existing PNGs and previews. Validation checks decoded pixel equality.
Pages runs marketing validation before copying approved assets, selects the hero
in the generated HTML (without a second JavaScript source swap), and removes the
Android fallback campaign from approved HTML before browsers discover its PNGs.
Social-preview PNG URLs and the unapproved fallback remain available.

The shared static loader waits for page load, two animation frames and an idle
callback (300 ms fallback), then uses two download slots for Android Dark, Android
Light, and any remaining Desktop campaign previews. It pauses queued speculative work in
hidden pages and preempts background requests for user selections. Save-Data,
2G and devices reporting at most 2 GB memory get no speculative work; 3G gets two
previews, and mobile viewports get four. Desktop can cache all three groups; mobile
keeps two, with one on the most constrained devices. These limits bound retained
image nodes, while the browser controls its own decoded-image memory. A complete
decoded group replaces the previous gallery atomically. Full-size dialogs show a
loading/error state until decoding completes. Ready navigation swaps synchronously;
uncached navigation retains the previous image until its replacement is decoded,
with a progress message only after 180 ms. Failures retain navigation and retry.
At most two decoded full images (current and next, within 64 MiB of RGBA pixels)
are retained, rather than a decoded theme set.



Clicking a gallery image or its card opens the lightbox at that image. Previous/Next
buttons and Left/Right keys navigate within the selected platform and theme, wrapping
at either end. A counter reports the position; Escape closes and returns focus to
the original thumbnail. Focus stays inside the modal. Touch users can swipe horizontally;
vertical scrolling and pinch gestures retain their browser behavior. Full-size images
remain available on demand, with navigation and retry during failures and loading.
Superseded downloads/decodes cannot replace the current image.
Decoded full-size images reveal with a 180 ms fade and a small directional slide
for Previous/Next navigation. Reduced-motion preferences disable the animation,
including when the preference changes while the lightbox is open. Navigation
and closing cancel an in-progress transition.

Full-size preparation starts at idle after eligible theme previews finish. The
current theme comes first, with one speculative full image at a time and low fetch
priority. The first/current image and its next neighbor are decoded. Remaining
images only warm the HTTP cache by streaming and discarding response chunks.
Opening a pending prefetch reuses its transfer; ready images reuse their nodes.
Foreground selections preempt unrelated speculation. Hidden pages abort/pause
full preparation and resume when visible. Save-Data, 2G, 3G and devices with at
most 2 GB RAM skip full speculation; other mobile layouts prepare two images in
their selected group. Explicit image opens still work under these limits.
Background failures/timeouts do not retry in a loop. No service worker, persistent
application cache or object-URL collection is required. See
[Fetch priority](https://web.dev/articles/fetch-priority) and
[image decoding](https://developer.mozilla.org/en-US/docs/Web/API/HTMLImageElement/decode).
Opening the lightbox prioritizes its current/next images over unrelated theme
previews: speculative preview work pauses while the modal is open, then resumes
on close. An early gallery click therefore does not wait for offscreen themes.

The viewer fills 98% of the available viewport while preserving the marketing
frame and aspect ratio. A translucent Previous/Next bar overlays the bottom of
the image; zoom and Close controls overlay the top. Controls keep 44-pixel targets.
Use +/− to zoom, 0 to fit, and 1 for actual size. Zoom stops at native 100% to avoid
enlarging bitmap pixels. Drag to pan with a mouse, use native touch panning, or
focus the zoomed image and press Shift with an arrow key. Double-click toggles
zoom. Navigation resets the zoom; ordinary Left/Right still change images.

Keyboard and focus behavior follow the WAI-ARIA
[modal dialog guidance](https://www.w3.org/WAI/ARIA/apg/patterns/dialog-modal/).

Previews use WebP quality 95 to preserve small interface details. Both Android
scanner preview QR codes decode to the project repository. Validation checks
dimensions, hashes, provenance, image quality, and QR decoding.

Install test-only dependencies from
`scripts/validation/gallery-browser-requirements.txt`, install Playwright Chromium,
then run `python scripts/validation/test_gallery_browser.py --report gallery-performance.json`.
Pages runs this test before deployment. It checks all three groups, cached node reuse,
no extra downloads/decoding on repeated switches, the decode barrier, rapid selection,
retry after failures, hidden-page scheduling, two-worker concurrency, constrained
budgets, fallbacks, responsive widths, and keyboard/full-resolution dialog behavior.

Local Chromium measurements (Windows, 1440 × 1000 viewport; three cold runs at
10 Mbit/s with 40 ms latency, medians) compared the previous site with these assets:

| Measurement | Previous | Optimized |
| --- | ---: | ---: |
| Window load | 6.47 s | 1.56 s |
| LCP | 1.13 s | 1.15 s |
| Images requested before window load, transfer | 5.43 MiB | 0.54 MiB |
| Image transfer by 7 s after load | 9.55 MiB | 1.92 MiB |
| Full-resolution gallery requests by that point | 11 | 0 |

LCP is effectively unchanged in this local sample; the measurements are not field
data or a guarantee on other browsers/devices. Unthrottled prepared switching took
3–18 ms through the next rendered frame (under the 100 ms target), with no new
requests or decode calls across twelve switches. Local preview decode calls took
0.2–11 ms. Real Android hardware and Safari/Firefox still require manual checks.

### Human approval

Run the local validation script, then manually inspect *every* image at full resolution for real brands, personal details, status-bar notifications, QR payloads, clip/truncation, correct theme, and icon assignment. Review fictional names/icons for trademark conflicts. Check ownership or permission for every graphical element. Compare the Windows and Android issuer lists and icon IDs. Inspect links and supported-platform claims. Do not call any image approved solely because the automated checks pass.
