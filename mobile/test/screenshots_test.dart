// Renders every screen to test/screenshots/*.png (run with --update-goldens); CI publishes them to the
// "screenshots-android" branch. Also a smoke test: every screen builds without errors in light and dark.
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:ironhawk/account.dart';
import 'package:ironhawk/app_state.dart';
import 'package:ironhawk/main.dart';
import 'package:ironhawk/screens/add.dart';
import 'package:ironhawk/screens/backup.dart';
import 'package:ironhawk/screens/home.dart';
import 'package:ironhawk/screens/lock.dart';
import 'package:ironhawk/screens/settings.dart';
import 'package:ironhawk/store.dart';

import 'fonts.dart';

/// Made-up accounts. Every name and key is invented.
List<OtpAccount> sampleAccounts() {
  final list = [
    OtpAccount(issuer: 'Northwind Mail', name: 'alex.rivera@northwind.example', secret: 'JBSWY3DPEHPK3PXPJBSWY3DPEHPK3PXP'),
    OtpAccount(issuer: 'Codeforge', name: 'arivera', secret: 'GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ'),
    OtpAccount(issuer: 'Tailspin Bank', name: 'Checking ••4417', secret: 'KRSXG5CTMVRXEZLUKN2XAZLSKNSWG4TFOQ', digits: 8, algorithm: 'SHA256'),
    OtpAccount(issuer: 'Wingtip Cloud', name: 'alex@rivera.example', secret: 'MFRGGZDFMZTWQ2LKNNWG23TPOBYXE43U', period: 60),
    OtpAccount(issuer: 'Fabrikam VPN', name: 'a.rivera', secret: 'ONSWG4TFORQXGZLUON2HE2LOM4QHI3ZA'),
    OtpAccount(issuer: 'Contoso', name: 'alex.rivera@contoso.example', secret: 'NBSWY3DPFQQHO33SNRSCCZLOMRSWY3DP', algorithm: 'SHA512'),
  ];
  for (final a in list) {
    a.validate();
  }
  return list;
}

void main() {
  setUpAll(loadAppFonts);
  const time = 1765000004; // a fixed moment, 16 seconds left on 30-second codes

  AppState makeState(String theme, {bool withAccounts = true, bool lock = false}) {
    final store = Store.memory()
      ..settings.theme = theme
      ..settings.lock = lock;
    final s = AppState(store, appVersion: '1.0.0');
    if (withAccounts) s.accounts.addAll(sampleAccounts());
    return s;
  }

  Future<void> shot(WidgetTester tester, String name, AppState state, Widget home, {Future<void> Function()? then}) async {
    tester.view.physicalSize = const Size(1080, 2340); // 360 × 780 at 3×
    tester.view.devicePixelRatio = 3;
    addTearDown(tester.view.reset);
    await tester.pumpWidget(IronHawkApp(state: state, home: home));
    for (var i = 0; i < 8; i++) {
      await tester.pump(const Duration(milliseconds: 100));
    }
    if (then != null) {
      await then();
      for (var i = 0; i < 8; i++) {
        await tester.pump(const Duration(milliseconds: 100));
      }
    }
    debugDisableShadows = false; // real shadows in the pictures (tests draw them as outlines by default)
    await tester.pump();
    try {
      await expectLater(find.byType(MaterialApp), matchesGoldenFile('screenshots/$name.png'));
    } finally {
      debugDisableShadows = true;
    }
    await tester.pumpWidget(const SizedBox());
  }

  for (final theme in ['light', 'dark']) {
    testWidgets('every screen ($theme)', (tester) async {
      final s = makeState(theme);
      await shot(tester, '01-welcome-$theme', makeState(theme, withAccounts: false), const HomeScreen(fixedTime: time));
      await shot(tester, '02-codes-$theme', s, const HomeScreen(fixedTime: time));
      await shot(tester, '03-add-menu-$theme', s, const HomeScreen(fixedTime: time), then: () async {
        await tester.tap(find.text('Add'));
      });
      await shot(tester, '04-add-$theme', s, AccountScreen(account: OtpAccount(), isNew: true, fixedTime: time));
      await shot(tester, '05-found-$theme', s, AccountScreen(account: OtpUri.parse(s.accounts[1].toUri()), isNew: true, found: true, fixedTime: time));
      await shot(tester, '06-edit-$theme', s, AccountScreen(account: s.accounts[0].copy(), isNew: false, fixedTime: time));
      await shot(tester, '07-menu-$theme', s, const HomeScreen(fixedTime: time), then: () async {
        await tester.longPress(find.text('Northwind Mail'));
      });
      await shot(tester, '08-backup-$theme', s, const BackupScreen());
      await shot(tester, '09-settings-$theme', makeState(theme, lock: true), const SettingsScreen());
      await shot(tester, '10-locked-$theme', s, const LockScreen(autoPrompt: false));
      expect(tester.takeException(), isNull);
    });
  }

  testWidgets('search filters the list', (tester) async {
    final s = makeState('light');
    await tester.pumpWidget(IronHawkApp(state: s, home: const HomeScreen(fixedTime: time)));
    await tester.pump();
    expect(find.text('Codeforge'), findsOneWidget);
    await tester.enterText(find.byType(TextField), 'north');
    await tester.pump();
    expect(find.text('Northwind Mail'), findsOneWidget);
    expect(find.text('Codeforge'), findsNothing);
  });

  testWidgets('cards show the right codes', (tester) async {
    tester.view.physicalSize = const Size(1080, 4800); // tall enough for every card
    tester.view.devicePixelRatio = 3;
    addTearDown(tester.view.reset);
    final s = makeState('light');
    await tester.pumpWidget(IronHawkApp(state: s, home: const HomeScreen(fixedTime: time)));
    await tester.pump();
    for (final a in s.accounts) {
      final code = a.codeAt(time);
      final grouped = code.length == 8 ? '${code.substring(0, 4)} ${code.substring(4)}' : '${code.substring(0, 3)} ${code.substring(3)}';
      expect(find.text(grouped), findsOneWidget, reason: a.issuer);
    }
  });
}
