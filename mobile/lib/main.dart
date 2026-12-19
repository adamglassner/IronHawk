import 'package:flutter/material.dart';
import 'package:path_provider/path_provider.dart';

import 'app_state.dart';
import 'screens/home.dart';
import 'screens/lock.dart';
import 'store.dart';
import 'theme.dart';
import 'widgets.dart';

const appVersion = '1.0.0';

Future<void> main() async {
  WidgetsFlutterBinding.ensureInitialized();
  final dir = await getApplicationSupportDirectory();
  final state = AppState(Store(dir, SecureKeyStore()), appVersion: appVersion);
  WidgetsBinding.instance.addObserver(state);
  await state.start();
  runApp(IronHawkApp(state: state));
}

class IronHawkApp extends StatefulWidget {
  const IronHawkApp({super.key, required this.state, this.home});
  final AppState state;

  /// Tests and screenshots can start on a particular screen.
  final Widget? home;

  @override
  State<IronHawkApp> createState() => _IronHawkAppState();
}

class _IronHawkAppState extends State<IronHawkApp> {
  final _nav = GlobalKey<NavigatorState>();
  late bool _locked = widget.state.locked;

  @override
  void initState() {
    super.initState();
    widget.state.addListener(_onState);
  }

  @override
  void dispose() {
    widget.state.removeListener(_onState);
    super.dispose();
  }

  /// Locking closes whatever was open on top.
  void _onState() {
    final l = widget.state.locked;
    if (l != _locked) {
      _locked = l;
      if (l) _nav.currentState?.popUntil((r) => r.isFirst);
    }
  }

  @override
  Widget build(BuildContext context) => App(
        state: widget.state,
        child: ListenableBuilder(
          listenable: widget.state,
          builder: (context, _) => MaterialApp(
            title: 'IronHawk',
            debugShowCheckedModeBanner: false,
            navigatorKey: _nav,
            theme: hawkTheme(Brightness.light),
            darkTheme: hawkTheme(Brightness.dark),
            themeMode: widget.state.themeMode,
            home: widget.home ?? (widget.state.locked ? const LockScreen() : const HomeScreen()),
          ),
        ),
      );
}
