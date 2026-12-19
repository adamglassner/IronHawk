import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:local_auth/local_auth.dart';

import 'account.dart';
import 'store.dart';

/// Fingerprint, face or screen lock (local_auth). Only gates the screen; the accounts' key stays in the Keystore.
class DeviceLock {
  static final _auth = LocalAuthentication();
  static bool Function()? fakeAvailable; // tests

  static Future<bool> available() async {
    if (fakeAvailable != null) return fakeAvailable!();
    try {
      return await _auth.isDeviceSupported();
    } catch (_) {
      return false;
    }
  }

  static Future<bool> verify(String reason) async {
    try {
      return await _auth.authenticate(localizedReason: reason, persistAcrossBackgrounding: true);
    } catch (_) {
      return false;
    }
  }
}

/// Copies codes as sensitive (Android 13+ hides them from clipboard previews) and clears them later.
class SecureClipboard {
  static const _channel = MethodChannel('ironhawk/clipboard');
  static Timer? _timer;
  static String? _copied;

  static Future<void> copy(String text, int clearAfterSeconds) async {
    try {
      await _channel.invokeMethod('copy', {'text': text});
    } on MissingPluginException {
      await Clipboard.setData(ClipboardData(text: text));
    } on PlatformException {
      await Clipboard.setData(ClipboardData(text: text));
    }
    _copied = text;
    _timer?.cancel();
    if (clearAfterSeconds > 0) _timer = Timer(Duration(seconds: clearAfterSeconds), clear);
  }

  static Future<void> clear() async {
    final c = _copied;
    _copied = null;
    if (c == null) return;
    try {
      final now = await Clipboard.getData('text/plain');
      if (now?.text != c) return;
      try {
        await _channel.invokeMethod('clear');
      } on MissingPluginException {
        await Clipboard.setData(const ClipboardData(text: ''));
      }
    } catch (_) {}
  }
}

/// Everything the screens share: the accounts, settings and the lock.
class AppState extends ChangeNotifier with WidgetsBindingObserver {
  AppState(this.store, {required this.appVersion});

  final Store store;
  final String appVersion;
  final List<OtpAccount> accounts = [];
  bool locked = false;
  String? loadError;
  DateTime? _leftAt;

  Settings get settings => store.settings;

  ThemeMode get themeMode => switch (settings.theme) { 'light' => ThemeMode.light, 'dark' => ThemeMode.dark, _ => ThemeMode.system };

  Future<void> start() async {
    await store.loadSettings();
    try {
      accounts
        ..clear()
        ..addAll(await store.load());
    } on StoreException catch (e) {
      loadError = e.message;
      await store.setAsideUnreadable();
    }
    locked = settings.lock;
    notifyListeners();
  }

  List<OtpAccount> sorted(String query) {
    final q = query.trim().toLowerCase();
    final list = accounts.where((a) => q.isEmpty || a.issuer.toLowerCase().contains(q) || a.name.toLowerCase().contains(q)).toList();
    if (settings.sort == 'added') {
      list.sort((a, b) => b.created.compareTo(a.created));
    } else {
      list.sort((a, b) {
        final t = a.title.toLowerCase().compareTo(b.title.toLowerCase());
        return t != 0 ? t : a.name.toLowerCase().compareTo(b.name.toLowerCase());
      });
    }
    return list;
  }

  bool contains(OtpAccount a) => accounts.any((x) => x.sameAs(a));

  Future<void> _save() async {
    await store.save(accounts);
    notifyListeners();
  }

  Future<void> add(OtpAccount a) async {
    accounts.add(a);
    await _save();
  }

  Future<void> update(OtpAccount a) async {
    final i = accounts.indexWhere((x) => x.id == a.id);
    if (i < 0) return;
    accounts[i] = a;
    await _save();
  }

  Future<void> remove(OtpAccount a) async {
    accounts.removeWhere((x) => x.id == a.id);
    await _save();
  }

  /// Adds the accounts that aren't here yet. Returns (added, skipped).
  Future<(int, int)> addMany(Iterable<OtpAccount> list) async {
    var added = 0, skipped = 0;
    for (final a in list) {
      if (a.validate() != null || contains(a)) {
        skipped++;
        continue;
      }
      if (accounts.any((x) => x.id == a.id)) a.id = OtpAccount.newId();
      accounts.add(a);
      added++;
    }
    if (added > 0) await _save();
    return (added, skipped);
  }

  Future<void> saveSettings() async {
    await store.saveSettings();
    notifyListeners();
  }

  // ----- Lock -----

  Future<bool> unlock() async {
    if (!locked) return true;
    if (await DeviceLock.verify('Unlock IronHawk to see your codes')) {
      locked = false;
      notifyListeners();
      return true;
    }
    return false;
  }

  void lockNow() {
    if (!settings.lock) return;
    locked = true;
    SecureClipboard.clear();
    notifyListeners();
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState s) {
    if (s == AppLifecycleState.paused || s == AppLifecycleState.hidden) {
      _leftAt ??= DateTime.now();
      if (settings.lock && settings.lockAfterMinutes == 0) lockNow();
    } else if (s == AppLifecycleState.resumed) {
      final left = _leftAt;
      _leftAt = null;
      if (left != null && settings.lock && DateTime.now().difference(left).inMinutes >= settings.lockAfterMinutes) lockNow();
    }
  }
}
