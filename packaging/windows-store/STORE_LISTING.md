# Microsoft Store listing copy

OTP Harbor is publicly available as Microsoft Store product `9P31KH5L924P`. Keep this reviewed copy aligned with every future Partner Center submission, and re-check field limits before editing the live listing. Screenshots must use synthetic accounts only.

Store page: `https://apps.microsoft.com/detail/9P31KH5L924P`

Windows Store deep link: `ms-windows-store://pdp/?productid=9P31KH5L924P`

Support URL: `https://github.com/Legends/otp-harbor/issues`

Privacy URL: `https://github.com/Legends/otp-harbor/blob/master/PRIVACY.md`

Website URL: `https://legends.github.io/otp-harbor/`

The website and README report the confirmed four-part Store package version
from `public-version.json`. The release notes below use the app's display
version. Every published Desktop or Android release refreshes the three
channels independently and dispatches Pages. The daily refresh also checks for
later Store approval and keeps the last confirmed version if the public catalog
is unavailable. Use the Store workflow's publication confirmation after
Partner Center approval if a manual update is needed.

## Partner Center visual assets

### Desktop campaign candidates

The first localized card compares light and dark using the production Avalonia account window
with synthetic accounts. The other six cards use original, non-photorealistic illustrations for
unlock, import, settings, backups, groups and favorites, and the separate icon-pack builder.

In **Store logos / Images for Store display**, upload these files from
`packaging/windows-store/assets` in the matching square slots:

- `store-app-tile-300x300.png` — 1:1 app tile
- `store-logo-150x150.png` — 1:1 150 x 150 Store logo
- `store-logo-71x71.png` — 1:1 71 x 71 Store logo

In the larger **Store logos** slots, upload:

- `store-poster-art-720x1080.png` — 9:16 poster art
- `store-box-art-1080x1080.png` — 1:1 box art

In **Trailers and additional assets / Windows 10 or Windows 11 and Xbox image**, upload:

- `store-super-hero-1920x1080.png` — 16:9 super hero art

Do not upload `assets/source/store-abstract-background.png`; it is only the generated source used
to compose the final assets. Poster and box art are primarily used in game-oriented Store layouts,
but Partner Center accepts them for this app listing and they keep the optional slots polished.

The `en-US`, `de-DE`, `fr-FR`, and `es-ES` galleries each contain eight promotional PNGs under
`packaging/windows-store/screenshots/<culture>/marketing`. Review them in this order.

1. `01-light-dark.png`
2. `02-account-import.png`
3. `03-backup.png`
4. `04-icon-pack-builder.png`
5. `05-settings.png`
6. `06-groups-favorites.png`
7. `07-app-lock.png`
8. `08-keyboard-shortcuts.png`

See `storeCampaignOrder` in the [marketing manifest](../../artifacts/marketing/manifest.json) for localized captions.
Regenerate on Windows with the pinned image dependencies and
`python scripts/marketing/Generate-MarketingAssets.py --windows-store-only`, then run
`scripts/marketing/Sync-WindowsStoreSubmissionAssets.ps1` to update the submission copies.
The generator copies the source PNGs from `packaging/windows-store/assets/source/<culture>-campaign`.
The manifest records the order, localized captions, artwork hashes, and the English reference used
for each localized illustration. Store artwork is delivered separately from the MSIX.

Run `python scripts/release/windows/partner_center_screenshots.py --locale all` to validate the
upload plan locally. Use `--locale de-DE`, `--locale fr-FR`, `--locale es-ES`, or `--locale en-US`
to select a listing. Run `python scripts/release/windows/partner_center_screenshots.py --show-draft`
with your Store credentials to print the numeric editable submission ID. With explicit
authorization, `--draft <submission-id> --apply` stages the
selected gallery in an existing editable draft. The uploader marks the selected listing’s previous
desktop screenshots as `PendingDelete` and verifies that the draft reflects the removal before it
uploads the new gallery. Committing the submission is a separate step.

The icon-pack slide describes how to build a pack with the separate tool and import it locally.
Third-party assets remain subject to their own licenses, trademark rights, and terms. Users are
responsible for compliant use. [OTP Harbor Icon Pack Builder](https://github.com/Legends/otp-harbor-icon-pack-builder)

The 2FAS illustration refers to file-format compatibility. The backup illustration
shows possible user-selected folder destinations, including locally synced folders. Review the
depicted third-party marks and applicable usage rights before public distribution.
[2FAS press kit](https://2fas.com/press-kit/) · [Google product branding](https://about.google/brand-resource-center/products-and-services/) · [Microsoft trademark guidance](https://www.microsoft.com/en-us/legal/intellectualproperty/trademarks)

The slides are promotional composites. Confirm their suitability against Microsoft's screenshot
guidance before authorizing an upload. [Microsoft Store screenshot guidance](https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/screenshots-and-images)

## English (en-US)

Product name: `OTP Harbor`

Short description: `Local-first TOTP authenticator with encrypted storage and no cloud account.`

Description:

> OTP Harbor is a GPLv3-licensed open-source TOTP and 2FA authenticator designed to keep your authentication secrets under your control. Accounts are stored in an encrypted local vault and no OTP Harbor cloud account is required.
>
> Add accounts manually or scan an otpauth QR code, search your account list, copy the current code, and configure automatic clipboard clearing and locking. Windows Hello provides convenient quick unlock while your master password remains the recovery method. Encrypted backups support deliberate recovery and migration.
>
> The complete corresponding source and GPLv3 license for each released version are available at https://github.com/Legends/otp-harbor/releases.

Key features:

- Encrypted local TOTP vault
- Windows Hello quick unlock with master-password recovery
- QR-code import and account QR display
- Search, editing, deletion, and timed clipboard clearing
- Idle, minimize, and Windows session locking
- Encrypted backup and restore
- English, German, French, and Spanish interface

Search terms: `TOTP,2FA,authenticator,OTP,offline,security`

## German (de-DE)

Product name: `OTP Harbor`

Short description: `Lokaler TOTP-Authenticator mit verschlüsseltem Speicher ohne Cloudkonto.`

Description:

> OTP Harbor ist ein unter GPLv3 lizenzierter quelloffener TOTP- und 2FA-Authenticator, bei dem Ihre Anmeldegeheimnisse unter Ihrer Kontrolle bleiben. Konten werden in einem verschlüsselten lokalen Tresor gespeichert; ein OTP-Harbor-Cloudkonto ist nicht erforderlich.
>
> Fügen Sie Konten manuell oder per otpauth-QR-Code hinzu, durchsuchen Sie die Kontoliste, kopieren Sie den aktuellen Code und konfigurieren Sie das automatische Leeren der Zwischenablage sowie die Sperrung. Windows Hello ermöglicht schnelles Entsperren, während das Masterpasswort die Wiederherstellungsmethode bleibt. Verschlüsselte Backups unterstützen eine kontrollierte Wiederherstellung und Migration.
>
> Der vollständige korrespondierende Quellcode und die GPLv3-Lizenz jeder veröffentlichten Version sind unter https://github.com/Legends/otp-harbor/releases verfügbar.

Key features:

- Verschlüsselter lokaler TOTP-Tresor
- Schnelles Entsperren mit Windows Hello und Masterpasswort-Wiederherstellung
- QR-Code-Import und Anzeige von Konto-QR-Codes
- Suche, Bearbeitung, Löschen und zeitgesteuertes Leeren der Zwischenablage
- Sperrung bei Leerlauf, Minimierung und Windows-Sitzungssperre
- Verschlüsseltes Backup und Wiederherstellung
- Oberfläche auf Englisch, Deutsch, Französisch und Spanisch

Search terms: `TOTP,2FA,Authentifikator,OTP,offline,Sicherheit`

## French (fr-FR)

Product name: `OTP Harbor`

Short description: `Authentificateur TOTP local avec stockage chiffré, sans compte cloud.`

Description:

> OTP Harbor est un authentificateur TOTP et 2FA open source sous licence GPLv3, conçu pour garder vos secrets d’authentification sous votre contrôle. Les comptes sont conservés dans un coffre local chiffré et aucun compte cloud OTP Harbor n’est requis.
>
> Ajoutez des comptes manuellement ou scannez un code QR otpauth, recherchez un compte, copiez le code actuel et configurez l’effacement automatique du presse-papiers ainsi que le verrouillage. Windows Hello permet un déverrouillage rapide, tandis que le mot de passe principal reste la méthode de récupération. Les sauvegardes chiffrées facilitent une récupération et une migration maîtrisées.
>
> Le code source correspondant complet et la licence GPLv3 de chaque version publiée sont disponibles sur https://github.com/Legends/otp-harbor/releases.

Key features:

- Coffre TOTP local chiffré
- Déverrouillage rapide avec Windows Hello et récupération par mot de passe principal
- Importation par code QR et affichage du code QR d’un compte
- Recherche, modification, suppression et effacement temporisé du presse-papiers
- Verrouillage après inactivité, réduction ou verrouillage de session Windows
- Sauvegarde et restauration chiffrées
- Interface en anglais, allemand, français et espagnol

Search terms: `TOTP,2FA,authentificateur,OTP,hors ligne,sécurité`

## Spanish (es-ES)

Product name: `OTP Harbor`

Short description: `Autenticador TOTP local con almacenamiento cifrado y sin cuenta en la nube.`

Description:

> OTP Harbor es un autenticador TOTP y 2FA de código abierto con licencia GPLv3, diseñado para mantener sus secretos de autenticación bajo su control. Las cuentas se guardan en un almacén local cifrado y no se necesita una cuenta de OTP Harbor en la nube.
>
> Añada cuentas manualmente o escanee un código QR otpauth, busque en la lista, copie el código actual y configure el borrado automático del portapapeles y el bloqueo. Windows Hello permite un desbloqueo rápido, mientras que la contraseña maestra sigue siendo el método de recuperación. Las copias de seguridad cifradas permiten una recuperación y migración controladas.
>
> El código fuente correspondiente completo y la licencia GPLv3 de cada versión publicada están disponibles en https://github.com/Legends/otp-harbor/releases.

Key features:

- Almacén TOTP local cifrado
- Desbloqueo rápido con Windows Hello y recuperación mediante contraseña maestra
- Importación mediante QR y visualización del QR de la cuenta
- Búsqueda, edición, eliminación y borrado temporizado del portapapeles
- Bloqueo por inactividad, minimización y bloqueo de sesión de Windows
- Copia de seguridad y restauración cifradas
- Interfaz en inglés, alemán, francés y español

Search terms: `TOTP,2FA,autenticador,OTP,sin conexión,seguridad`

## Version 3.0.6 release notes

English: `Keeps your position in long account lists after copying a code instead of returning to the top when the confirmation disappears.`

German: `Behält nach dem Kopieren eines Codes die Position in langen Kontolisten bei, anstatt beim Ausblenden der Bestätigung zum Anfang zurückzuspringen.`

French: `Conserve votre position dans les longues listes de comptes après la copie d’un code, au lieu de revenir en haut lorsque la confirmation disparaît.`

Spanish: `Mantiene la posición en listas de cuentas largas después de copiar un código, en lugar de volver al principio cuando desaparece la confirmación.`

### Draft version 3.0.0 release notes

English: `Adds Light and Dark themes, account groups and favourites, optional locally imported icon packs, safer v2 vault migration with rollback snapshots, and clearer conflict review for backups and older vaults.`

German: `Führt helle und dunkle Designs, Kontogruppen und Favoriten, optional lokal importierte Symbolpakete, eine sicherere Migration von v2-Tresoren mit Rollback-Sicherungen sowie eine übersichtlichere Konfliktprüfung für Backups und ältere Tresore ein.`

French: `Ajoute les thèmes clair et sombre, les groupes de comptes et les favoris, des packs d’icônes importés localement en option, une migration plus sûre des coffres v2 avec instantanés de restauration et un examen plus clair des conflits pour les sauvegardes et les anciens coffres.`

Spanish: `Añade temas claro y oscuro, grupos de cuentas y favoritos, paquetes de iconos importados localmente de forma opcional, una migración más segura de bóvedas v2 con instantáneas de reversión y una revisión más clara de conflictos para copias de seguridad y bóvedas anteriores.`
