<p align="center"><img src="assets/ironhawk-256.png" width="128" alt="IronHawk icon"></p>

# IronHawk

A free authenticator for **Windows** and **Android** from **Bytehawk Studio**, part of the Hawk suite. It makes the six-digit codes sites ask for when you sign in with two-step verification (TOTP), the same job as Google Authenticator or Microsoft Authenticator, with Bytehawk's Hawkline look.

**Local only.** IronHawk never connects to the internet: no account, no sync, no tracking. Your accounts are encrypted on your PC or phone, and codes are made right there from each site's setup key. The Android app doesn't even ask for internet access.

## What it does

- **Add an account** the way the site offers:
  - **Scan screen** (Windows): with the site's QR code showing in your browser, click Scan screen. IronHawk steps out of the way, looks at every monitor and fills in the details.
  - **Scan QR code** (Android): point the camera at the QR code on your computer screen.
  - **Open image / Paste**: a screenshot or photo of the QR code, a copied QR code picture, or a pasted `otpauth://` link.
  - **Type the setup key**: the code the site shows under its QR code. More options covers SHA256/SHA512, 7 or 8 digits and 60-second codes for the few sites that use them.
  - Before saving, IronHawk shows the code it will make so you can check it against the site.
- **Codes**: every account as a card with its live code and a countdown ring. Click (or tap) a card to copy the code. Near the end of a code's time the next code shows too. Search, sort A to Z or newest first, and pick each account's color.
- **Copying stays local**: on Windows, copied codes are kept out of clipboard history and cloud clipboard sync, and cleared after 30 seconds (adjustable). Android marks them as sensitive so they aren't shown in clipboard previews.
- **Edit and delete**: rename an account or change its color; delete asks first and reminds you to turn two-step sign-in off on the site (or keep its backup codes).
- **Lock** (optional): on Windows, an IronHawk password; IronHawk then opens locked and locks itself after a few minutes idle and when Windows locks. On Android, unlock with your fingerprint, face or screen lock.
- **Backup & move**:
  - **Encrypted backup** (`.ironhawk`): every account in one file, encrypted with a password you choose. Windows and Android open each other's backups, so this is also how you move to a new PC or phone.
  - **Show QR code**: put one account's setup QR code on the PC screen and scan it with your phone, nothing sent over the internet.
  - **Setup links**: import a text file of `otpauth://` links (most authenticator apps can export these), or export them to move to another app.
- Light and dark mode.

## How your accounts are protected

| | Windows | Android |
|---|---|---|
| Where | `%AppData%\IronHawk\accounts.ironhawk` (previous version kept as `.bak`) | The app's private storage |
| Encryption | AES-256-GCM, fresh random nonce on every save | AES-256-GCM, fresh random nonce on every save |
| Key | Random, wrapped with Windows DPAPI so only your Windows account on this PC can open it; or, with an IronHawk password, made from it with PBKDF2-SHA256 (600,000 rounds) | Random, kept in the Android Keystore |
| Lock | Optional IronHawk password, auto-lock, locks with Windows | Optional fingerprint / face / screen lock |
| Network | None | No internet permission at all |
| Device backups | n/a | Turned off (`allowBackup=false`), and screenshots of the app are blocked |

Backups use AES-256-GCM with a key made from the backup password (PBKDF2-SHA256, 600,000 rounds, random salt). The file format is in [`src/IronHawk.Core/SecureFile.cs`](src/IronHawk.Core/SecureFile.cs).

There's no recovery: if you forget your IronHawk password or backup password, nobody (including Bytehawk Studio) can open them. Keep a backup, and keep each site's backup codes too.

## Download

- **Windows:** `IronHawk-<version>-Setup.exe` (or the portable zip) from [Releases](https://github.com/adamglassner/IronHawk/releases), or through the **Bytehawk Studio Launcher**, which installs and updates it.
- **Android:** `IronHawk-Android-<version>.apk` from the `android-v…` releases. Open it on your phone to install (allow installs from your browser or Files app when Android asks). Android 7 or later.

## Build it

- **Windows** (needs the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)): `run.bat` to run, `.\build.ps1` for the exe, zip and installer (needs Inno Setup 6), `dotnet test tests/IronHawk.Tests` for the tests.
- **Android** (needs Flutter): see [`mobile/README.md`](mobile/README.md).

## Project layout

| Path | What |
|---|---|
| `src/IronHawk.Core` | One-time codes (RFC 4226/6238), `otpauth://` links, the account file and backup formats. No Windows parts, fully unit-tested |
| `src/IronHawk.Desktop` | The Windows app (WPF, .NET 8), Hawkline interface |
| `src/IronHawk.Desktop/Services/QrCodes.cs` | Screen capture and QR reading/drawing (ZXing.Net), all on the PC |
| `src/IronHawk.Desktop/Services/Store.cs` | Saving, DPAPI / password protection, lock and unlock |
| `tests/` | Unit tests, and `vectors.json`: a backup both the Windows and Android tests open, so the formats stay compatible |
| `mobile/` | IronHawk for Android (Flutter) |
| `installer/` | Inno Setup script |
| `tools/` | Icon and installer artwork generators |

## Releases

- **Windows:** change `<Version>` in `src/IronHawk.Desktop/IronHawk.Desktop.csproj` and push to `main`. CI runs the tests, builds, runs the in-app self-test and installer test, and publishes release `v<version>`.
- **Android:** change `version:` in `mobile/pubspec.yaml` and push. CI tests, builds the APK, checks it starts on an emulator and publishes release `android-v<version>` (never marked latest, so the launcher keeps installing the Windows app).

© 2026 Bytehawk Studio. MIT License.
