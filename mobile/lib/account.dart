import 'dart:math';

import 'otp.dart';

/// One site's two-step sign-in. Same fields and JSON as IronHawk for Windows (IronHawk.Core/OtpAccount.cs).
class OtpAccount {
  OtpAccount({
    String? id,
    this.issuer = '',
    this.name = '',
    this.secret = '',
    this.algorithm = 'SHA1',
    this.digits = 6,
    this.period = 30,
    this.color = '',
    DateTime? created,
  })  : id = id ?? newId(),
        created = created ?? DateTime.now().toUtc();

  String id;
  String issuer;
  String name;
  String secret;
  String algorithm;
  int digits;
  int period;
  String color;
  DateTime created;

  static final _random = Random.secure();
  static String newId() => List.generate(16, (_) => _random.nextInt(256).toRadixString(16).padLeft(2, '0')).join();

  String get title => issuer.trim().isNotEmpty ? issuer : (name.trim().isNotEmpty ? name : 'Account');
  String get subtitle => issuer.trim().isEmpty ? '' : name;

  String get monogram {
    final words = title.split(RegExp(r'[ .\-_@]+')).where((w) => w.isNotEmpty).toList();
    if (words.isEmpty) return '?';
    if (words.length == 1) return words[0].substring(0, 1).toUpperCase();
    return (words[0].substring(0, 1) + words[1].substring(0, 1)).toUpperCase();
  }

  String codeAt(int unixSeconds) => Otp.totp(Base32.decode(secret) ?? const [], unixSeconds, period: period, digits: digits, algorithm: algorithm);

  /// Checks and tidies the fields. Returns an error a person can act on, or null.
  String? validate() {
    issuer = issuer.trim();
    name = name.trim();
    if (issuer.isEmpty && name.isEmpty) return "Give the account a name, like the site it's for.";
    final clean = Base32.clean(secret);
    if (clean == null || clean.isEmpty) {
      return secret.trim().isEmpty
          ? 'Enter the setup key the site showed you.'
          : "That setup key has characters setup keys don't use. Setup keys are letters A to Z and numbers 2 to 7.";
    }
    if (clean.length < 8) return 'That setup key is too short. Check that you copied all of it.';
    secret = clean;
    algorithm = Otp.normalizeAlgorithm(algorithm);
    if (digits < 6 || digits > 8) return 'Codes can have 6, 7 or 8 digits.';
    if (period < 10 || period > 300) return 'The time step must be between 10 and 300 seconds.';
    if (color.isEmpty) color = Palette.forName(title);
    return null;
  }

  OtpAccount copy() => OtpAccount.fromJson(toJson());

  Map<String, dynamic> toJson() => {
        'id': id,
        'issuer': issuer,
        'name': name,
        'secret': secret,
        'algorithm': algorithm,
        'digits': digits,
        'period': period,
        'color': color,
        'created': created.toUtc().toIso8601String(),
      };

  factory OtpAccount.fromJson(Map<String, dynamic> j) => OtpAccount(
        id: '${j['id'] ?? newId()}',
        issuer: '${j['issuer'] ?? ''}',
        name: '${j['name'] ?? ''}',
        secret: '${j['secret'] ?? ''}',
        algorithm: '${j['algorithm'] ?? 'SHA1'}',
        digits: (j['digits'] as num?)?.toInt() ?? 6,
        period: (j['period'] as num?)?.toInt() ?? 30,
        color: '${j['color'] ?? ''}',
        created: DateTime.tryParse('${j['created'] ?? ''}') ?? DateTime.now().toUtc(),
      );

  /// otpauth://totp/… (what a setup QR code holds).
  String toUri() {
    final label = Uri.encodeComponent(issuer.isEmpty ? name : '$issuer:$name');
    final sb = StringBuffer('otpauth://totp/$label?secret=$secret');
    if (issuer.isNotEmpty) sb.write('&issuer=${Uri.encodeComponent(issuer)}');
    if (algorithm != 'SHA1') sb.write('&algorithm=$algorithm');
    if (digits != 6) sb.write('&digits=$digits');
    if (period != 30) sb.write('&period=$period');
    return sb.toString();
  }

  /// True if [other] is the same site, account and setup key.
  bool sameAs(OtpAccount other) =>
      other.secret == secret && other.issuer.toLowerCase() == issuer.toLowerCase() && other.name.toLowerCase() == name.toLowerCase();
}

/// Tile colors that read well with white letters, picked from the name (the same list as Windows).
class Palette {
  static const colors = [
    '#3B6FD4', '#D9622B', '#2E8B6E', '#8C4FD1', '#C93A62', '#1F8FB3',
    '#B7811A', '#5A6B7E', '#3F9142', '#B4462E', '#4C5FD6', '#0F7C86',
  ];

  /// FNV-1a over UTF-16 code units, like Windows, so an account gets the same color on both.
  static String forName(String name) {
    var h = 2166136261;
    for (final c in name.toLowerCase().codeUnits) {
      h = ((h ^ c) * 16777619) & 0xFFFFFFFF;
    }
    return colors[h % colors.length];
  }
}

/// Reads otpauth:// setup links.
class OtpUri {
  /// Throws [FormatException] with a message a person can act on.
  static OtpAccount parse(String text) {
    text = text.trim();
    if (text.toLowerCase().startsWith('otpauth-migration://')) {
      throw const FormatException("That's a Google Authenticator export code. Add each account with its own setup key or QR code from the site instead.");
    }
    final uri = Uri.tryParse(text) ?? Uri.tryParse(text.replaceAll(' ', '%20'));
    if (!text.toLowerCase().startsWith('otpauth://') || uri == null) {
      throw const FormatException("That isn't a setup link. Setup links start with otpauth://.");
    }
    final type = uri.host.toLowerCase();
    if (type == 'hotp') {
      throw const FormatException('This is a counter-based (HOTP) code. IronHawk makes time-based codes (TOTP), which is what almost every site uses.');
    }
    if (type != 'totp') throw const FormatException("IronHawk doesn't recognize this kind of setup link.");

    final q = <String, String>{};
    for (final part in uri.query.split('&')) {
      if (part.isEmpty) continue;
      final eq = part.indexOf('=');
      final k = _decode(eq < 0 ? part : part.substring(0, eq)).toLowerCase();
      final v = eq < 0 ? '' : _decode(part.substring(eq + 1));
      q.putIfAbsent(k, () => v);
    }
    final label = _decode(uri.path.startsWith('/') ? uri.path.substring(1) : uri.path);
    var issuer = q['issuer'] ?? '';
    var name = label;
    final colon = label.indexOf(':');
    if (colon >= 0) {
      name = label.substring(colon + 1).trim();
      if (issuer.isEmpty) issuer = label.substring(0, colon).trim();
    }
    final a = OtpAccount(
      issuer: issuer.trim(),
      name: name.trim(),
      secret: q['secret'] ?? '',
      algorithm: q['algorithm'] ?? 'SHA1',
      digits: int.tryParse(q['digits'] ?? '') ?? 6,
      period: int.tryParse(q['period'] ?? '') ?? 30,
    );
    if (a.secret.isEmpty) throw const FormatException('That setup link has no secret in it.');
    final error = a.validate();
    if (error != null) throw FormatException(error);
    return a;
  }

  static String _decode(String s) {
    try {
      return Uri.decodeComponent(s.replaceAll('+', ' '));
    } catch (_) {
      return s;
    }
  }

  static (OtpAccount?, String?) tryParse(String text) {
    try {
      return (parse(text), null);
    } on FormatException catch (e) {
      return (null, e.message);
    }
  }

  /// Every otpauth:// link in a block of text, and how many couldn't be used.
  static (List<OtpAccount>, int) parseMany(String text) {
    final list = <OtpAccount>[];
    var skipped = 0;
    for (final m in RegExp(r'''otpauth://[^\s"'<>]+''', caseSensitive: false).allMatches(text)) {
      final (a, _) = tryParse(m.group(0)!);
      if (a != null) {
        list.add(a);
      } else {
        skipped++;
      }
    }
    return (list, skipped);
  }
}
