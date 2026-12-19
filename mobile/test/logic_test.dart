import 'dart:convert';
import 'dart:io';

import 'package:flutter_test/flutter_test.dart';
import 'package:ironhawk/account.dart';
import 'package:ironhawk/otp.dart';
import 'package:ironhawk/secure.dart';
import 'package:ironhawk/store.dart';

void main() {
  group('codes', () {
    final k1 = ascii.encode('12345678901234567890');
    final k2 = ascii.encode('12345678901234567890123456789012');
    final k5 = ascii.encode('1234567890123456789012345678901234567890123456789012345678901234');

    test('RFC 6238 test vectors (8 digits)', () {
      const rows = [
        (59, '94287082', '46119246', '90693936'),
        (1111111109, '07081804', '68084774', '25091201'),
        (1111111111, '14050471', '67062674', '99943326'),
        (1234567890, '89005924', '91819424', '93441116'),
        (2000000000, '69279037', '90698825', '38618901'),
        (20000000000, '65353130', '77737706', '47863826'),
      ];
      for (final r in rows) {
        expect(Otp.totp(k1, r.$1, digits: 8, algorithm: 'SHA1'), r.$2);
        expect(Otp.totp(k2, r.$1, digits: 8, algorithm: 'SHA256'), r.$3);
        expect(Otp.totp(k5, r.$1, digits: 8, algorithm: 'SHA512'), r.$4);
      }
    });

    test('RFC 4226 test vectors', () {
      const expected = ['755224', '287082', '359152', '969429', '338314', '254676', '287922', '162583', '399871', '520489'];
      for (var i = 0; i < expected.length; i++) {
        expect(Otp.hotp(k1, i), expected[i]);
      }
    });

    test('base32 round trip and forgiveness', () {
      expect(Base32.decode('GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ'), k1);
      expect(Base32.decode('gezd gnbv gy3t qojq-gezd gnbv gy3t qojq=='), k1);
      expect(Base32.encode(k1), 'GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ');
      expect(Base32.decode('ABC1'), isNull);
      expect(Base32.encode(utf8.encode('foo')), 'MZXW6');
    });

    test('grouping and countdown', () {
      expect(Otp.group('123456'), '123 456');
      expect(Otp.group('12345678'), '1234 5678');
      expect(Otp.secondsLeft(60), 30);
      expect(Otp.secondsLeft(89), 1);
    });
  });

  group('setup links', () {
    test('a full link', () {
      final a = OtpUri.parse('otpauth://totp/ACME%20Co:john.doe@email.com?secret=HXDMVJECJJWSRB3HWIZR4IFUGFTMXBOZ&issuer=ACME%20Co&algorithm=SHA256&digits=8&period=60');
      expect([a.issuer, a.name, a.secret, a.algorithm, a.digits, a.period], ['ACME Co', 'john.doe@email.com', 'HXDMVJECJJWSRB3HWIZR4IFUGFTMXBOZ', 'SHA256', 8, 60]);
    });

    test('issuer from the label, defaults, messy key', () {
      final a = OtpUri.parse('otpauth://totp/Example:alice@google.com?secret=jbsw%20y3dp%20ehpk%203pxp');
      expect([a.issuer, a.name, a.secret, a.algorithm, a.digits, a.period], ['Example', 'alice@google.com', 'JBSWY3DPEHPK3PXP', 'SHA1', 6, 30]);
    });

    test('round trip through toUri', () {
      final a = OtpAccount(issuer: 'Big & Co', name: 'me@x.com', secret: 'JBSWY3DPEHPK3PXP', digits: 8, algorithm: 'SHA512');
      expect(a.validate(), isNull);
      final b = OtpUri.parse(a.toUri());
      expect([b.issuer, b.name, b.secret, b.digits, b.algorithm], [a.issuer, a.name, a.secret, a.digits, a.algorithm]);
    });

    test('rejections have a message', () {
      for (final link in [
        'https://example.com',
        'otpauth://hotp/X?secret=JBSWY3DPEHPK3PXP&counter=1',
        'otpauth://totp/X',
        'otpauth://totp/X?secret=NOT*BASE32',
        'otpauth-migration://offline?data=abc',
      ]) {
        expect(() => OtpUri.parse(link), throwsA(isA<FormatException>().having((e) => e.message, 'message', isNotEmpty)), reason: link);
      }
    });

    test('finds links in text', () {
      final (list, skipped) = OtpUri.parseMany(
          'Exported:\notpauth://totp/A:a?secret=JBSWY3DPEHPK3PXP\n\n"otpauth://totp/B?secret=GEZDGNBVGY3TQOJQ&issuer=B"\notpauth://hotp/C?secret=JBSWY3DPEHPK3PXP');
      expect(list.map((a) => a.issuer), ['A', 'B']);
      expect(skipped, 1);
    });
  });

  group('files', () {
    List<OtpAccount> sample() => [
          OtpAccount(issuer: 'GitHub', name: 'alex', secret: 'JBSWY3DPEHPK3PXP'),
          OtpAccount(issuer: 'Contoso', name: 'alex@contoso.com', secret: 'GEZDGNBVGY3TQOJQ', digits: 8, period: 60, algorithm: 'SHA256'),
        ];

    test('the account file round trips and needs the key', () async {
      final store = Store.memory();
      await store.save(sample());
      final raw = (await store.rawFile())!;
      expect(raw, isNot(contains('JBSWY3DPEHPK3PXP')));
      expect(raw, isNot(contains('GitHub')));
      final back = await store.load();
      expect(back.map((a) => a.issuer), ['GitHub', 'Contoso']);
      expect(back[1].codeAt(1700000000), sample()[1].codeAt(1700000000));
      await expectLater(AccountFile.read(Seal.randomBytes(32), raw), throwsA(anything));
    });

    test('backup round trip, wrong password, tampering', () async {
      final json = await Backup.create(sample(), 'correct horse', iterations: 20000);
      expect(Backup.isBackup(json), isTrue);
      expect(json, isNot(contains('JBSWY3DPEHPK3PXP')));
      expect((await Backup.open(json, 'correct horse')).length, 2);
      await expectLater(Backup.open(json, 'wrong'), throwsA(isA<WrongPasswordException>()));
      final o = jsonDecode(json) as Map<String, dynamic>;
      final data = o['data'] as String;
      o['data'] = '${data.substring(0, 10)}${data[10] == 'A' ? 'B' : 'A'}${data.substring(11)}';
      await expectLater(Backup.open(jsonEncode(o), 'correct horse'), throwsA(isA<WrongPasswordException>()));
      await expectLater(Backup.open('{"format":"other"}', 'x'), throwsA(isA<FormatException>()));
    });

    // tests/vectors.json is written by IronHawk for Windows; opening it here keeps the two apps' backups compatible.
    test('opens a backup made by IronHawk for Windows, with the same codes and colors', () async {
      final v = jsonDecode(await File('../tests/vectors.json').readAsString()) as Map<String, dynamic>;
      final accounts = await Backup.open(jsonEncode(v['backup']), v['password'] as String);
      expect(accounts.length, v['count']);
      for (final c in (v['codes'] as List).cast<Map<String, dynamic>>()) {
        final a = accounts.firstWhere((a) => a.issuer == c['issuer']);
        expect(a.codeAt((c['time'] as num).toInt()), c['code'], reason: '${c['issuer']} at ${c['time']}');
      }
      for (final a in accounts) {
        expect(Palette.forName(a.title), a.color, reason: a.title);
        expect(a.created.year, 2026);
      }
      // …and a backup made here opens again with the same data (Windows opens this format in its tests).
      final again = await Backup.open(await Backup.create(accounts, 'x', iterations: 20000), 'x');
      expect(again.map((a) => a.toJson()), accounts.map((a) => a.toJson()));
    });
  });
}
