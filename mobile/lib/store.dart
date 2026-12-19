import 'dart:convert';
import 'dart:io';

import 'package:flutter_secure_storage/flutter_secure_storage.dart';

import 'account.dart';
import 'secure.dart';

/// Where the account file's key lives: the Android Keystore (through flutter_secure_storage).
abstract class KeyStore {
  Future<String?> read(String key);
  Future<void> write(String key, String value);
}

class SecureKeyStore implements KeyStore {
  static const _s = FlutterSecureStorage(aOptions: AndroidOptions(encryptedSharedPreferences: true));
  @override
  Future<String?> read(String key) => _s.read(key: key);
  @override
  Future<void> write(String key, String value) => _s.write(key: key, value: value);
}

class MemoryKeyStore implements KeyStore {
  final _m = <String, String>{};
  @override
  Future<String?> read(String key) async => _m[key];
  @override
  Future<void> write(String key, String value) async => _m[key] = value;
}

/// Settings (nothing secret).
class Settings {
  String theme = 'system'; // system, light, dark
  bool lock = false; // ask for fingerprint / face / screen lock
  int lockAfterMinutes = 1; // 0 = as soon as you leave the app
  int clipboardSeconds = 30; // 0 = never clear
  String sort = 'name'; // name, added

  Map<String, dynamic> toJson() => {'theme': theme, 'lock': lock, 'lockAfterMinutes': lockAfterMinutes, 'clipboardSeconds': clipboardSeconds, 'sort': sort};

  void load(Map<String, dynamic> j) {
    theme = '${j['theme'] ?? theme}';
    lock = j['lock'] == true;
    lockAfterMinutes = (j['lockAfterMinutes'] as num?)?.toInt() ?? lockAfterMinutes;
    clipboardSeconds = (j['clipboardSeconds'] as num?)?.toInt() ?? clipboardSeconds;
    sort = '${j['sort'] ?? sort}';
  }
}

class StoreException implements Exception {
  StoreException(this.message);
  final String message;
  @override
  String toString() => message;
}

/// The accounts on this phone: accounts.ironhawk (AES-256-GCM) in the app's private folder, and settings.json.
class Store {
  Store(this.dir, this.keys);

  /// Tests: keeps everything in memory.
  Store.memory()
      : dir = null,
        keys = MemoryKeyStore();

  final Directory? dir;
  final KeyStore keys;
  final settings = Settings();
  List<int>? _key;
  String? _memoryFile;

  static const _keyName = 'ironhawk.accounts.key';

  File? get _file => dir == null ? null : File('${dir!.path}/accounts.ironhawk');
  File? get _settingsFile => dir == null ? null : File('${dir!.path}/settings.json');

  Future<void> loadSettings() async {
    final f = _settingsFile;
    if (f == null || !await f.exists()) return;
    try {
      settings.load(jsonDecode(await f.readAsString()) as Map<String, dynamic>);
    } catch (_) {/* defaults */}
  }

  Future<void> saveSettings() async {
    final f = _settingsFile;
    if (f != null) await f.writeAsString(jsonEncode(settings.toJson()));
  }

  Future<List<int>> _getKey({bool create = false}) async {
    if (_key != null) return _key!;
    final stored = await keys.read(_keyName);
    if (stored != null) return _key = base64.decode(stored);
    if (!create) throw StoreException('missing key');
    final k = Seal.randomBytes(32);
    await keys.write(_keyName, base64.encode(k));
    return _key = k;
  }

  Future<List<OtpAccount>> load() async {
    final text = await _readFile();
    if (text == null) return [];
    try {
      return await AccountFile.read(await _getKey(), text);
    } catch (_) {
      throw StoreException(
          "IronHawk couldn't open your saved accounts. If you restored this phone or moved the app, the key that opens them stays with the old phone. Restore an IronHawk backup instead.");
    }
  }

  Future<void> save(List<OtpAccount> accounts) async {
    final text = await AccountFile.write(await _getKey(create: true), accounts);
    final f = _file;
    if (f == null) {
      _memoryFile = text;
      return;
    }
    final tmp = File('${f.path}.tmp');
    await tmp.writeAsString(text, flush: true);
    await tmp.rename(f.path);
  }

  /// Keeps an unreadable file aside so a fresh start doesn't overwrite it.
  Future<void> setAsideUnreadable() async {
    final f = _file;
    if (f != null && await f.exists()) await f.rename('${f.path}.unreadable-${DateTime.now().millisecondsSinceEpoch}');
    _memoryFile = null;
  }

  Future<String?> _readFile() async {
    final f = _file;
    if (f == null) return _memoryFile;
    return await f.exists() ? await f.readAsString() : null;
  }

  /// For the tests: the file as it is on disk.
  Future<String?> rawFile() => _readFile();
}
