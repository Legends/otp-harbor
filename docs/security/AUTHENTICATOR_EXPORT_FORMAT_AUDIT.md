# Authenticator export-format audit

OTP Harbor recognizes plaintext account files from their contents. The
[supported formats](AUTHENTICATOR_IMPORT.md#authenticator-migration-and-supported-fields)
table records each input family and the fields that identify it.

When adding a format, verify the documented schema or the actual exporter.
Use independent interoperability readers as secondary evidence. Build fixtures
with synthetic identities and secrets, and record the precise schema versions
the reader accepts.

Supported file and QR parsers normalize TOTP entries to the common Account
model. An imported record ID does not supply the native vault identity.
Passwords, passkeys, notes, arbitrary metadata and unsupported OTP types stay
outside the account model. A standard TOTP URI or QR can be used when an
application offers no compatible account export.

An encrypted third-party file must be rejected even when it also carries
plaintext-looking fields. OTP Harbor's own encrypted backup readers remain
available. Detecting a format never authorizes an account write. The shared
import flow validates entries, presents conflicts, creates a recovery backup
and commits only after confirmation.

See [parser regression coverage](AUTHENTICATOR_IMPORT_PARITY.md) for the tested
schema and input boundaries.
