# IronHawk for Android

The IronHawk authenticator on your phone. Flutter, Android 7+ (API 24). Made by Bytehawk Studio.

Local only, like IronHawk for Windows: the app has **no internet permission** (CI checks the APK), no account and no
sync. Codes are made on the phone from each site's setup key (TOTP, RFC 6238).

| Screen | What it does |
| --- | --- |
| **Codes** | A Hawkline header with search, and a card per account with its live code and a countdown ring (and the next code near the end). Tap a card to copy; long-press or ⋯ for Copy, Edit and Delete. Sort A to Z or newest first. |
| **Add** | Scan QR code (camera), scan from a picture, enter a setup key, or paste a setup link. Shows the code before saving so you can check it against the site. More options: SHA256/SHA512, 7–8 digits, 60-second codes. |
| **Backup & move** | Encrypted `.ironhawk` backups that IronHawk for Windows opens too, restore, and import/export of `otpauth://` setup links. To bring one account from a PC, use Show QR code in IronHawk for Windows and scan it. |
| **Settings** | Lock with fingerprint, face or screen lock (right away or after 1–15 minutes in the background), how soon copied codes are cleared, theme. |

## Security

- Accounts are in `accounts.ironhawk` in the app's private storage, encrypted with AES-256-GCM. The key is random and
  kept in the Android Keystore (flutter_secure_storage), never in the file. Formats: [`lib/secure.dart`](lib/secure.dart),
  the same as Windows (`src/IronHawk.Core/SecureFile.cs`).
- Backups: AES-256-GCM with a key from the backup password (PBKDF2-SHA256, 600,000 rounds).
- The window is marked secure (no screenshots, screen recordings or recent-apps previews), Android backups and
  device transfer are off for the app, and copied codes are marked sensitive (hidden from clipboard previews) and
  cleared after 30 seconds.

## Tests

- `test/logic_test.dart`: RFC 6238 and RFC 4226 vectors, base32, setup links, the account file and backups, and a
  backup made by IronHawk for Windows ([`../tests/vectors.json`](../tests/vectors.json)) with its codes and colors.
- `test/screenshots_test.dart`: every screen in light and dark (published to the `screenshots-android` branch), search,
  and the codes on the cards.

## Build

CI creates the Android project with `flutter create`, then `tool/patch_native.py android` sets the name, permissions,
backups, minSdk and the secure MainActivity (see [`.github/workflows/android.yml`](../.github/workflows/android.yml)).
Locally:

```
cd mobile
flutter create --platforms=android --org com.bytehawkstudio --project-name ironhawk --no-pub .
rm -f test/widget_test.dart
cp -r android-res/. android/app/src/main/res/
python3 tool/patch_native.py android
flutter test
flutter build apk --release
```

Releasing: change `version:` in `pubspec.yaml` (and `appVersion` in `lib/main.dart`) and push to `main`. CI publishes
release `android-v<version>` with `IronHawk-Android-<version>.apk`.
