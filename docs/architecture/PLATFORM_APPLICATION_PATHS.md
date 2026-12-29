# Platform application paths

## Status

`IPlatformApplicationPaths` is the source of application filesystem locations. Windows, macOS, and Linux adapters implement the policy below without creating directories or weakening filesystem permissions. The Avalonia composition root selects the host implementation and registers it as the single application-wide instance.

## Path policy

| Asset | Windows | macOS | Linux | Android |
|---|---|---|---|---|
| Packaged configuration | Executable directory, `appsettings.json` | Application bundle/resource directory | Executable/resource directory | Packaged application configuration |
| Vault | `%AppData%\OTP-Harbor\master.vault` | `~/Library/Application Support/otp-harbor/master.vault` | `$XDG_DATA_HOME/otp-harbor/master.vault` | Private app files, `otp-harbor/master.vault` |
| Authorization envelope | `%AppData%\OTP-Harbor\authorization-envelope.bin` | `~/Library/Application Support/otp-harbor/authorization-envelope.bin` | `$XDG_DATA_HOME/otp-harbor/authorization-envelope.bin` | Private app files, `otp-harbor/authorization-envelope.bin` |
| Preferences | `%AppData%\OTP-Harbor\preferences.json` | `~/Library/Application Support/otp-harbor/preferences.json` | `$XDG_CONFIG_HOME/otp-harbor/preferences.json` | Private app files, `otp-harbor/preferences.json` |
| Rotating vault backups | Beside the vault (`master.vault.bak1`…`.bak5`) | Beside the vault (`master.vault.bak1`…`.bak5`) | Beside the vault (`master.vault.bak1`…`.bak5`) | Beside the vault (`master.vault.bak1`…`.bak5`) |
| Logs | `%AppData%\OTP-Harbor\Logs` | `~/Library/Logs/otp-harbor` | `$XDG_STATE_HOME/otp-harbor/logs` | Private app cache, `Logs` |
| Update state | `%AppData%\OTP-Harbor\autoupdate-state.json` | `~/Library/Application Support/otp-harbor/autoupdate-state.json` | `$XDG_STATE_HOME/otp-harbor/autoupdate-state.json` | Private app files, `otp-harbor/autoupdate-state.json` |

### Windows Store: logical versus physical paths

The Windows paths above are the logical paths requested by the application. In a
virtualized MSIX process, Windows presents the package's private AppData through
those same paths. For OTP Harbor's Store family the physical locations are:

- v2: `%LocalAppData%\Packages\Legends77.OTPHarbor_bev6xjqt2jr8t\LocalCache\Roaming\TOTP-Manager\master.totp`
- v3: `%LocalAppData%\Packages\Legends77.OTPHarbor_bev6xjqt2jr8t\LocalCache\Roaming\OTP-Harbor\master.vault`

Both released v2 and v3 request their respective directories under logical
`Environment.SpecialFolder.ApplicationData`. Startup migration inside the Store
process therefore operates on its package view; external, unpackaged test tools
must also consider the physical package paths explicitly. A portable v2 build has
no MSIX redirection and normally writes to real `%AppData%\TOTP-Manager` instead.
Do not treat a portable-to-Store test as an installed Store-v2-to-Store-v3 update.
See [Microsoft's MSIX AppData behavior](https://learn.microsoft.com/en-us/windows/msix/desktop/desktop-to-uwp-behind-the-scenes#appdata-operations-on-windows-10-version-1903-and-later).

Linux adapters must use these fallbacks when the corresponding absolute XDG variable is absent:

- `XDG_CONFIG_HOME`: `~/.config`
- `XDG_DATA_HOME`: `~/.local/share`
- `XDG_STATE_HOME`: `~/.local/state`

Relative XDG locations are invalid and must not be accepted as application storage roots.

## Compatibility and migration

- Android startup migrates the private `files/TOTP-Manager` directory to `files/otp-harbor`. macOS migrates the data and log directories under `~/Library/Application Support` and `~/Library/Logs` to `otp-harbor`.
- Linux startup checks all distinct XDG roots after acquiring the instance lock and before opening logs or preferences. It renames each `totp-manager` directory to its sibling `otp-harbor` when the destination is absent or empty. Each rename preserves the entire directory, including hidden files and backups. If a move fails, the next startup resumes with the remaining roots.
- Linux, macOS and Android reject symbolic links at either application directory and stop before moving anything if both directories in a root contain data. This prevents a second vault or a different lock preference from silently taking precedence. A directory rename preserves file permissions and encrypted contents.
- Windows startup moves the legacy `%AppData%\TOTP-Manager` directory to `%AppData%\OTP-Harbor` only when the current directory is absent or empty; it never merges or overwrites two populated directories.
- Existing configuration overrides for the vault path remain supported and take precedence over adapter defaults.
- Default-path installations migrate `master.totp` and its `.bak1`…`.bak5` generations to `master.vault` on first startup. The encrypted file format is unchanged. Migration hardens each source file before a same-directory atomic rename, never overwrites an existing destination, and leaves a legacy file in place when its corresponding destination already exists.
- Rotating vault backups remain adjacent to the configured vault on every platform. The platform `BackupDirectory` property is reserved for future backup-policy extraction and must not be presented as the current rotating-backup location.
- A future Windows-to-portable migration must discover the existing roaming-data files before creating a new layout. It must use atomic copy/verification and leave rollback data intact.
- Path comparisons and migration fixtures must not contain real secrets.

## Security impact

- The filename migration changes neither vault encryption nor the storage format.
- Platform adapters must fail closed when a required trusted user directory cannot be resolved. They must never fall back to the current working directory or plaintext storage.
- Directory creation and permission hardening remain filesystem boundary operations. OS-specific ACL policy sits behind `IPlatformFileSecurity`; Unix adapters must follow [the platform file-security policy](../security/PLATFORM_FILE_SECURITY.md).
- Logs remain outside secret-bearing data files and must continue through the existing redaction pipeline.
