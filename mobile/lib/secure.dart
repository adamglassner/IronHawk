import 'dart:convert';
import 'dart:isolate';
import 'dart:math';
import 'dart:typed_data';

import 'package:cryptography/cryptography.dart';

import 'account.dart';

/// AES-256-GCM sealing and PBKDF2-SHA256 password keys: the same formats as IronHawk for Windows
/// (IronHawk.Core/SecureFile.cs). Sealed text is "v1." + base64(nonce ‖ ciphertext ‖ tag).
class Seal {
  static const iterations = 600000;
  static final _random = Random.secure();
  static final _aes = AesGcm.with256bits(nonceLength: 12);

  static Uint8List randomBytes(int n) => Uint8List.fromList(List.generate(n, (_) => _random.nextInt(256)));

  /// Slow on purpose; runs in a background isolate so the screen stays smooth.
  static Future<Uint8List> keyFromPassword(String password, List<int> salt, [int rounds = iterations]) =>
      Isolate.run(() => _derive(password, salt, rounds));

  static Future<Uint8List> _derive(String password, List<int> salt, int rounds) async {
    final k = await Pbkdf2(macAlgorithm: Hmac.sha256(), iterations: rounds, bits: 256).deriveKey(secretKey: SecretKey(utf8.encode(password)), nonce: salt);
    return Uint8List.fromList(await k.extractBytes());
  }

  static Future<String> close(List<int> key, List<int> plain, String aad) async {
    final box = await _aes.encrypt(plain, secretKey: SecretKey(key), nonce: randomBytes(12), aad: utf8.encode(aad));
    return 'v1.${base64.encode([...box.nonce, ...box.cipherText, ...box.mac.bytes])}';
  }

  /// Throws [SecretBoxAuthenticationError] if the key is wrong or the data was changed.
  static Future<Uint8List> open(List<int> key, String sealed, String aad) async {
    if (!sealed.startsWith('v1.')) throw const FormatException('Unknown format.');
    final all = base64.decode(sealed.substring(3));
    if (all.length < 28) throw const FormatException('The file is damaged.');
    final box = SecretBox(all.sublist(12, all.length - 16), nonce: all.sublist(0, 12), mac: Mac(all.sublist(all.length - 16)));
    return Uint8List.fromList(await _aes.decrypt(box, secretKey: SecretKey(key), aad: utf8.encode(aad)));
  }
}

List<int> _accountsJson(List<OtpAccount> list) => utf8.encode(jsonEncode({'accounts': [for (final a in list) a.toJson()]}));

List<OtpAccount> _accountsFrom(List<int> bytes) {
  final j = jsonDecode(utf8.decode(bytes)) as Map<String, dynamic>;
  return [for (final a in (j['accounts'] as List? ?? const [])) OtpAccount.fromJson((a as Map).cast<String, dynamic>())];
}

/// The account file on this phone. Its key is random and kept in the Android Keystore (never in the file).
class AccountFile {
  static const aad = 'ironhawk-accounts-v1';

  static Future<String> write(List<int> key, List<OtpAccount> accounts) async => const JsonEncoder.withIndent('  ').convert({
        'format': 'ironhawk-accounts',
        'v': 1,
        'protection': 'keystore',
        'data': await Seal.close(key, _accountsJson(accounts), aad),
      });

  static Future<List<OtpAccount>> read(List<int> key, String text) async {
    final j = jsonDecode(text) as Map<String, dynamic>;
    if (j['format'] != 'ironhawk-accounts') throw const FormatException("This isn't an IronHawk account file.");
    if (j['v'] != 1) throw const FormatException('This account file was made by a newer IronHawk.');
    return _accountsFrom(await Seal.open(key, '${j['data']}', aad));
  }
}

class WrongPasswordException implements Exception {
  @override
  String toString() => "That password isn't right.";
}

/// Password-protected backups (.ironhawk) that IronHawk for Windows and Android both open.
class Backup {
  static const aad = 'ironhawk-backup-v1';
  static const extension = '.ironhawk';

  static Future<String> create(List<OtpAccount> accounts, String password, {int iterations = Seal.iterations}) async {
    final salt = Seal.randomBytes(16);
    final key = await Seal.keyFromPassword(password, salt, iterations);
    return const JsonEncoder.withIndent('  ').convert({
      'format': 'ironhawk-backup',
      'v': 1,
      'created': DateTime.now().toUtc().toIso8601String(),
      'count': accounts.length,
      'kdf': {'name': 'pbkdf2-sha256', 'iterations': iterations, 'salt': base64.encode(salt)},
      'data': await Seal.close(key, _accountsJson(accounts), aad),
    });
  }

  static bool isBackup(String text) {
    try {
      return (jsonDecode(text) as Map)['format'] == 'ironhawk-backup';
    } catch (_) {
      return false;
    }
  }

  /// Throws [WrongPasswordException] or [FormatException].
  static Future<List<OtpAccount>> open(String text, String password) async {
    final Map<String, dynamic> j;
    try {
      j = (jsonDecode(text) as Map).cast<String, dynamic>();
    } catch (_) {
      throw const FormatException("This isn't an IronHawk backup.");
    }
    if (j['format'] != 'ironhawk-backup') throw const FormatException("This isn't an IronHawk backup.");
    if (j['v'] != 1) throw const FormatException('This backup was made by a newer IronHawk. Update IronHawk to open it.');
    final kdf = (j['kdf'] as Map?)?.cast<String, dynamic>();
    if (kdf == null) throw const FormatException('The backup is damaged.');
    final rounds = (kdf['iterations'] as num?)?.toInt() ?? Seal.iterations;
    if (rounds < 10000 || rounds > 10000000) throw const FormatException('The backup is damaged.');
    final key = await Seal.keyFromPassword(password, base64.decode('${kdf['salt']}'), rounds);
    try {
      final list = _accountsFrom(await Seal.open(key, '${j['data']}', aad));
      for (final a in list) {
        a.validate();
      }
      return list;
    } on SecretBoxAuthenticationError {
      throw WrongPasswordException();
    }
  }
}
