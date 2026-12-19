# Changelog

## IronHawk for Windows 1.0.0 (December 2026)

First release, alongside IronHawk for Android 1.0.0 (see [mobile/CHANGELOG.md](mobile/CHANGELOG.md)).

- Add accounts by scanning a setup QR code on the screen, from a picture or a copied image, from a pasted `otpauth://` link, or by typing the setup key (SHA1/SHA256/SHA512, 6 to 8 digits, any time step). A live preview shows the code before saving.
- Codes page: a card per account with its live code, a countdown ring and the next code near the end. Click to copy; search; sort A to Z or newest first; account colors.
- Copied codes stay out of clipboard history and cloud clipboard, and clear after 30 seconds (adjustable).
- Edit, delete (with a reminder about the site's own two-step setting) and Show QR code to move an account to a phone.
- Accounts encrypted with AES-256-GCM on this PC: DPAPI-protected by default, or with an optional IronHawk password (PBKDF2-SHA256), auto-lock and lock with Windows.
- Encrypted `.ironhawk` backups (shared with IronHawk for Android), and import/export of `otpauth://` setup links.
- Hawkline interface, light and dark mode. Never connects to the internet.
