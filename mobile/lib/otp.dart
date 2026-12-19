import 'dart:typed_data';

import 'package:crypto/crypto.dart';

/// RFC 4226 (HOTP) and RFC 6238 (TOTP) one-time codes. The same results as IronHawk for Windows (IronHawk.Core/Otp.cs).
class Otp {
  static const algorithms = ['SHA1', 'SHA256', 'SHA512'];

  static String totp(List<int> key, int unixSeconds, {int period = 30, int digits = 6, String algorithm = 'SHA1'}) =>
      hotp(key, (unixSeconds < 0 ? 0 : unixSeconds) ~/ (period < 1 ? 1 : period), digits: digits, algorithm: algorithm);

  static String hotp(List<int> key, int counter, {int digits = 6, String algorithm = 'SHA1'}) {
    final msg = ByteData(8)..setInt64(0, counter, Endian.big);
    final hash = switch (normalizeAlgorithm(algorithm)) { 'SHA256' => sha256, 'SHA512' => sha512, _ => sha1 };
    final mac = Hmac(hash, key).convert(msg.buffer.asUint8List()).bytes;
    final offset = mac[mac.length - 1] & 0x0F;
    final binary = ((mac[offset] & 0x7F) << 24) | (mac[offset + 1] << 16) | (mac[offset + 2] << 8) | mac[offset + 3];
    var mod = 1;
    for (var i = 0; i < digits; i++) {
      mod *= 10;
    }
    return (binary % mod).toString().padLeft(digits, '0');
  }

  static int secondsLeft(int unixSeconds, [int period = 30]) => period - unixSeconds % period;

  static int now() => DateTime.now().millisecondsSinceEpoch ~/ 1000;

  /// "123456" → "123 456", "12345678" → "1234 5678".
  static String group(String code) => switch (code.length) {
        6 || 7 => '${code.substring(0, 3)} ${code.substring(3)}',
        8 => '${code.substring(0, 4)} ${code.substring(4)}',
        _ => code,
      };

  static String normalizeAlgorithm(String? a) {
    final s = (a ?? '').trim().toUpperCase().replaceAll('-', '').replaceAll('HMAC', '');
    return s == 'SHA256' || s == 'SHA512' ? s : 'SHA1';
  }
}

/// RFC 4648 base32. Decoding forgives spaces, dashes, lower case and padding.
class Base32 {
  static const _alphabet = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567';

  /// Upper case without spaces, dashes or padding; null if it has characters base32 doesn't use.
  static String? clean(String? text) {
    if (text == null) return null;
    final sb = StringBuffer();
    for (final ch in text.split('')) {
      if (ch == ' ' || ch == '-' || ch == '=' || ch == '\t' || ch == '\r' || ch == '\n') continue;
      final u = ch.toUpperCase();
      if (!_alphabet.contains(u)) return null;
      sb.write(u);
    }
    return sb.toString();
  }

  static Uint8List? decode(String? text) {
    final s = clean(text);
    if (s == null || s.isEmpty) return null;
    final out = <int>[];
    var buffer = 0, bits = 0;
    for (final ch in s.split('')) {
      buffer = ((buffer << 5) | _alphabet.indexOf(ch)) & 0xFFFF;
      bits += 5;
      if (bits >= 8) {
        bits -= 8;
        out.add((buffer >> bits) & 0xFF);
      }
    }
    return Uint8List.fromList(out);
  }

  static String encode(List<int> data) {
    final sb = StringBuffer();
    var buffer = 0, bits = 0;
    for (final b in data) {
      buffer = ((buffer << 8) | b) & 0xFFFF;
      bits += 8;
      while (bits >= 5) {
        bits -= 5;
        sb.write(_alphabet[(buffer >> bits) & 31]);
      }
    }
    if (bits > 0) sb.write(_alphabet[(buffer << (5 - bits)) & 31]);
    return sb.toString();
  }
}
