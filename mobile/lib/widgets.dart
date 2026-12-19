import 'dart:math';

import 'package:flutter/material.dart';

import 'account.dart';
import 'app_state.dart';
import 'theme.dart';

/// Makes the [AppState] available to every screen: `App.of(context)`.
class App extends InheritedNotifier<AppState> {
  const App({super.key, required AppState state, required super.child}) : super(notifier: state);

  static AppState of(BuildContext context) => context.dependOnInheritedWidgetOfExactType<App>()!.notifier!;
  static AppState read(BuildContext context) => context.getInheritedWidgetOfExactType<App>()!.notifier!;
}

void toast(BuildContext context, String message) {
  final m = ScaffoldMessenger.maybeOf(context);
  m?.hideCurrentSnackBar();
  m?.showSnackBar(SnackBar(content: Text(message, style: const TextStyle(color: Colors.white)), duration: const Duration(seconds: 3)));
}

Future<bool> confirm(BuildContext context, String title, String body, String action, {bool danger = true}) async {
  final cs = Theme.of(context).colorScheme;
  final r = await showDialog<bool>(
    context: context,
    builder: (c) => AlertDialog(
      title: Text(title),
      content: Text(body, style: TextStyle(color: cs.onSurfaceVariant, height: 1.4)),
      actions: [
        TextButton(onPressed: () => Navigator.pop(c, false), child: const Text('Cancel')),
        FilledButton(
          style: danger
              ? FilledButton.styleFrom(backgroundColor: Hawk.danger, foregroundColor: Colors.white, minimumSize: const Size(0, 44))
              : FilledButton.styleFrom(minimumSize: const Size(0, 44)),
          onPressed: () => Navigator.pop(c, true),
          child: Text(action),
        ),
      ],
    ),
  );
  return r == true;
}

/// Asks for a password (twice when [isNew]). [check] runs before closing and can turn it down with a message.
Future<String?> askPassword(BuildContext context,
    {required String title, String? help, String action = 'OK', bool isNew = false, Future<String?> Function(String)? check}) {
  return showDialog<String>(context: context, barrierDismissible: false, builder: (c) => _PasswordDialog(title, help, action, isNew, check));
}

class _PasswordDialog extends StatefulWidget {
  const _PasswordDialog(this.title, this.help, this.action, this.isNew, this.check);
  final String title, action;
  final String? help;
  final bool isNew;
  final Future<String?> Function(String)? check;

  @override
  State<_PasswordDialog> createState() => _PasswordDialogState();
}

class _PasswordDialogState extends State<_PasswordDialog> {
  final _a = TextEditingController(), _b = TextEditingController();
  String? _error;
  bool _busy = false;

  Future<void> _ok() async {
    final p = _a.text;
    String? error;
    if (p.isEmpty) {
      error = 'Type a password.';
    } else if (widget.isNew && p.length < 8) {
      error = "Use at least 8 characters. A few words together make a password that's long and easy to remember.";
    } else if (widget.isNew && p != _b.text) {
      error = "The two passwords don't match.";
    }
    if (error == null && widget.check != null) {
      setState(() => _busy = true);
      error = await widget.check!(p);
      if (!mounted) return;
      setState(() => _busy = false);
    }
    if (error != null) {
      setState(() => _error = error);
      return;
    }
    if (mounted) Navigator.pop(context, p);
  }

  @override
  Widget build(BuildContext context) {
    final cs = Theme.of(context).colorScheme;
    return AlertDialog(
      title: Text(widget.title),
      content: SingleChildScrollView(
        child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.start, children: [
          if (widget.help != null) Padding(padding: const EdgeInsets.only(bottom: 14), child: Text(widget.help!, style: TextStyle(color: cs.onSurfaceVariant, height: 1.4))),
          TextField(controller: _a, autofocus: true, obscureText: true, enabled: !_busy, decoration: InputDecoration(labelText: widget.isNew ? 'New password' : 'Password'), onSubmitted: (_) => _ok()),
          if (widget.isNew) ...[
            const SizedBox(height: 12),
            TextField(controller: _b, obscureText: true, enabled: !_busy, decoration: const InputDecoration(labelText: 'Type it again'), onSubmitted: (_) => _ok()),
          ],
          if (_error != null) Padding(padding: const EdgeInsets.only(top: 12), child: Text(_error!, style: TextStyle(color: cs.error))),
          if (_busy) const Padding(padding: EdgeInsets.only(top: 16), child: LinearProgressIndicator()),
        ]),
      ),
      actions: [
        TextButton(onPressed: _busy ? null : () => Navigator.pop(context), child: const Text('Cancel')),
        FilledButton(style: FilledButton.styleFrom(minimumSize: const Size(0, 44)), onPressed: _busy ? null : _ok, child: Text(widget.action)),
      ],
    );
  }
}

/// The colored tile with an account's initials.
class Monogram extends StatelessWidget {
  const Monogram(this.account, {super.key, this.size = 44});
  final OtpAccount account;
  final double size;

  @override
  Widget build(BuildContext context) => Container(
        width: size,
        height: size,
        alignment: Alignment.center,
        decoration: BoxDecoration(
          color: hexColor(account.color.isEmpty ? Palette.forName(account.title) : account.color),
          borderRadius: BorderRadius.circular(size * 0.28),
        ),
        child: Text(account.monogram, style: TextStyle(color: Colors.white, fontWeight: FontWeight.w700, fontSize: size * (account.monogram.length > 1 ? 0.36 : 0.44))),
      );
}

/// The countdown ring around the seconds left.
class CountdownRing extends StatelessWidget {
  const CountdownRing({super.key, required this.secondsLeft, required this.period, this.size = 34});
  final int secondsLeft, period;
  final double size;

  @override
  Widget build(BuildContext context) {
    final urgent = secondsLeft <= 5;
    final color = urgent ? Hawk.dangerOf(context) : Hawk.emberOf(context);
    final cs = Theme.of(context).colorScheme;
    return SizedBox(
      width: size,
      height: size,
      child: CustomPaint(
        painter: _RingPainter(secondsLeft / period, color, cs.surfaceContainerHigh),
        child: Center(
          child: Text('$secondsLeft', style: TextStyle(fontSize: size * 0.36, fontWeight: FontWeight.w600, color: urgent ? color : cs.onSurfaceVariant)),
        ),
      ),
    );
  }
}

class _RingPainter extends CustomPainter {
  _RingPainter(this.fraction, this.color, this.track);
  final double fraction;
  final Color color, track;

  @override
  void paint(Canvas canvas, Size size) {
    const w = 3.0;
    final rect = Rect.fromLTWH(w / 2, w / 2, size.width - w, size.height - w);
    canvas.drawArc(rect, 0, 2 * pi, false, Paint()
      ..color = track
      ..style = PaintingStyle.stroke
      ..strokeWidth = w);
    canvas.drawArc(rect, -pi / 2, 2 * pi * fraction.clamp(0, 1), false, Paint()
      ..color = color
      ..style = PaintingStyle.stroke
      ..strokeCap = StrokeCap.round
      ..strokeWidth = w);
  }

  @override
  bool shouldRepaint(_RingPainter old) => old.fraction != fraction || old.color != color || old.track != track;
}

/// A rounded card with an optional header.
class SectionCard extends StatelessWidget {
  const SectionCard({super.key, this.title, this.icon, required this.children, this.padding = const EdgeInsets.fromLTRB(16, 14, 16, 14)});
  final String? title;
  final IconData? icon;
  final List<Widget> children;
  final EdgeInsets padding;

  @override
  Widget build(BuildContext context) {
    final cs = Theme.of(context).colorScheme;
    return Card(
      child: Padding(
        padding: padding,
        child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
          if (title != null)
            Padding(
              padding: const EdgeInsets.only(bottom: 8),
              child: Row(children: [
                if (icon != null) Padding(padding: const EdgeInsets.only(right: 8), child: Icon(icon, size: 19, color: cs.primary)),
                Expanded(child: Text(title!, style: Theme.of(context).textTheme.titleMedium)),
              ]),
            ),
          ...children,
        ]),
      ),
    );
  }
}

/// Muted explanatory text.
class Hint extends StatelessWidget {
  const Hint(this.text, {super.key, this.padding = EdgeInsets.zero});
  final String text;
  final EdgeInsets padding;
  @override
  Widget build(BuildContext context) =>
      Padding(padding: padding, child: Text(text, style: TextStyle(color: Theme.of(context).colorScheme.onSurfaceVariant, fontSize: 13.5, height: 1.4)));
}

/// The code digits' style: bold with figures that all take the same width, so codes don't jiggle as they change.
TextStyle codeStyle(BuildContext context, double size) => TextStyle(
      fontSize: size,
      fontWeight: FontWeight.w700,
      letterSpacing: 1.5,
      color: Hawk.code(context),
      fontFeatures: const [FontFeature.tabularFigures()],
    );
