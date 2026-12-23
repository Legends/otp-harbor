# v3 marketing release readiness

This is the local preparation state. It is not approval to publish the website, a release, or a Microsoft Store submission.

## Capture inventory

| Platform | Theme | Capture entries | Website gallery |
| --- | --- | ---: | --- |
| Desktop | Light and Dark | 22 | Eight English Windows Store illustrations, starting with the theme comparison |
| Android | Light | 7 | Account list, Settings, QR scanning, and Backup and Restore |
| Android | Dark | 7 | Account list, Settings, QR scanning, and Backup and Restore |

The canonical captures are under `source/`. Six Android captures were refreshed from the running app with synthetic data on an isolated Android 14 emulator. The website gallery has 16 cards under `website/optimized/`, with eight desktop illustrations and eight Android frames. Light/Dark account-list comparisons remain under `composites/`. Android comparisons crop the phone status and navigation bars. `manifest.json` records source and generated hashes, dimensions, platform, theme, app placements and Store order.

Four scanner QR composites encode `https://legends.github.io/otp-harbor/` and pass decode validation. Two Windows Security cutouts have transparent backgrounds and preserve prompt pixels from the user's captures. All six are clearly marked as composites, excluded from the Store gallery. The Desktop scanner names a third-party authenticator, and the biometric cutouts display Windows Security branding, so those four are review-only under the fictional-only marketing rule.

The Android Light swipe captures show partially drawn icons and are excluded from the gallery. Older Desktop Light screenshots showed retired demo names and are excluded. The discarded Android Dark account-list capture contained a visible Loading state; it was replaced by the user's clean 21:55 capture.

The Android gallery uses its Settings screen and a labeled concept illustration for the Backup and Restore card. The Windows Store illustrations have their own provenance records.

## Store package state

The optional `store/windows/icons/otp-harbor-tile-300.png` is generated from the application's own 1024-pixel icon. `manifest.json` lists recommended Desktop screenshot slots, captions and current readiness. The fixed-width app produced 950-pixel account lists and 1300-pixel settings windows. Conservative Store gallery candidates use those exact captured app pixels centered on neutral frames of at least 1366 × 768; the app UI is never upscaled or repainted. The branded campaign under `store/windows/promotional/` uses eight supplied English illustrations and eight localized variants each in German, French, and Spanish. Every gallery opens with a light/dark comparison. The manifest records the artwork and capture provenance for each image.

Android submission candidates live under `store/android`: eight 1920 × 1080 Dark/Light website campaign images, six 1080 × 1920 Play/Fastlane phone screenshots, a 1024 × 500 feature graphic and a 512 × 512 high-resolution icon. The packaging and Fastlane copies are synchronized by hash. The backup/restore campaign uses a labeled project-owned concept illustration; the scanner uses a labeled demonstration QR. All candidates pass technical dimensions but still require full-resolution visual, legal and store-policy review.

## Automated verification

- The Windows campaign generator produced 32 gallery candidates. The sync script verified that the local submission copies match by SHA-256.
- `Validate-MarketingAssets.ps1 -RequireCaptures` passed with 26 synthetic accounts, 26 distinct original icon assets and 36 source captures. It checks provenance hashes, aspect and size, metadata, gallery references, QR payload and transparent alpha.
- Public website and Android marketing checks passed. The Chromium suite covers desktop and Android navigation, responsive widths, bounded preloading, and the full-size image dialog.

## Manual release blockers

1. Have a qualified human review the 26 fictional names and original marks for trademark conflicts and confirm graphic ownership. The preliminary exact-name screen is documented in `TRADEMARK_REVIEW.md`; it is not legal clearance.
2. Inspect every gallery image at full size for fictional accounts, icon consistency, no personal information, correct theme, no rendering artifacts and accessible alt text. The empty account-editor screens include ordinary functional placeholder examples, which the user explicitly accepted; no demo account or icon uses a real service identity.
3. Review the branded campaign and neutral screenshot candidates against the Store rules. Confirm usage rights for the third-party marks depicted in the import and backup cards. The branded gallery uses supplied or localized illustrations. The actual screenshots use native app pixels.
4. Set `publicationStatus` in `manifest.json` to `approved for website publication` only after human visual/legal approval and the required capture validation. The Pages workflow otherwise keeps the existing published campaign images as fallback and does not copy the v3 gallery.
5. Confirm the exact v3 release version and public availability from release and Store evidence before changing download claims. Do not publish, submit to Partner Center or release from this preparation branch without the user's authorization.
