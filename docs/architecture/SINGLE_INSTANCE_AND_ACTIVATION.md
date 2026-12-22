# Single instance and activation

`SingleInstanceCoordinator` keeps startup policy independent of operating-system transport:

- `IInstanceLock` reports `Acquired`, `Recovered`, or `AlreadyRunning`.
- `IActivationDispatcher` sends a versioned `ApplicationActivationRequest`.

The native desktop host uses `NamedMutexInstanceLock` with a current-user name on Windows, macOS, and Linux. Flatpak uses a kernel lock on its shared `$XDG_RUNTIME_DIR/app/$FLATPAK_ID` directory because separate sandboxes can see different temporary directories. The activation socket lives in the same private directory. Stable and local-validation branches of the same Flatpak app ID share ownership, as they do app data. Native and Flatpak launches use separate scopes for their respective storage.

The activation pipe uses `PipeOptions.CurrentUserOnly`. The protocol has a version, kind, and bounded payload length. Standard window activation carries no payload. Explicit debug-only import commands can carry local paths. OTP seeds, passwords, and file contents stay out of the protocol. Unsupported values are ignored.

A secondary process exits only after the primary accepts the request; failed redirection produces a non-zero exit code. The primary posts accepted activation to Avalonia's UI dispatcher, restores a minimized main window, and activates it. Activation never changes authorization state, so a locked window remains locked.

Shutdown closes the activation listener before releasing ownership so the next primary can bind the socket safely. The Flatpak kernel lock is released when the owning process exits, including after a crash. Tests cover failed signaling during startup, redirection to the current primary, and relaunch after release.
