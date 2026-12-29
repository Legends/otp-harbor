# Authenticator import regression coverage

Supported plaintext export layouts and versions are listed in
[Authenticator migration and supported fields](AUTHENTICATOR_IMPORT.md).

- Aegis JSON vault imports accept outer version 1 and database versions 1–3. Duplicate
  JSON fields are rejected, including in the nested OTP data. An issuer-less
  entry uses its sole nonempty label as the issuer.
- 2FAS JSON service backups accept schemas 1–4. Optional OTP parameter defaults are
  retained. Nonblank encryption markers reject the file even when a services
  array is present.
- Plaintext URI lists, including Ente Auth exports, exclude entries marked with
  `codeDisplay.trashed`. Invalid or contradictory deletion metadata rejects the file.
- Bitwarden login exports exercise the standard CSV header and the exact six-header,
  nine-value mobile layout. Duplicate metadata must agree with the TOTP URI.
  Blank separators in the full CSV layout are covered. Explicit password
  protection classifies a JSON export as encrypted.
- LastPass-compatible version-1 JSON account lists and Proton Authenticator
  version-1 entry lists preserve supported TOTP parameters. Unknown versions
  and unsupported OTP types are rejected.
- Google Authenticator transfer QR regressions cover bounded migration payloads, versions 1–2,
  multipart transfers and confirmation before account writes.

The shared review keeps deletion counts as transient diagnostics. An
all-deleted file returns a localized acknowledgement before preview, backup or
commit. Invalid active entries reject the whole file. Desktop and Android use
the same account merge and confirmation policy.

`ProviderFormatParityTests` and the account import tests use synthetic schema
fixtures. Presentation tests cover exclusion counts and localization on both
hosts. The [synthetic import kit](../../testing/fixtures/authenticator-imports/README.md)
supports device validation without real account exports.
