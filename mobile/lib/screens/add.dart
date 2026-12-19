import 'dart:async';

import 'package:file_picker/file_picker.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:mobile_scanner/mobile_scanner.dart';

import '../account.dart';
import '../otp.dart';
import '../theme.dart';
import '../widgets.dart';
import 'home.dart';

/// Add: scan a QR code, read one from a picture, type the setup key or paste a setup link.
Future<void> startAdd(BuildContext context) async {
  final choice = await showModalBottomSheet<String>(
    context: context,
    builder: (c) => SafeArea(
      child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.start, children: [
        const Padding(padding: EdgeInsets.fromLTRB(20, 0, 20, 8), child: Text('Add account', style: TextStyle(fontSize: 20, fontWeight: FontWeight.w700))),
        _option(c, Icons.qr_code_scanner_rounded, 'Scan QR code', 'Point the camera at the QR code the site shows', 'scan'),
        _option(c, Icons.image_outlined, 'Scan from a picture', 'A screenshot or photo of the QR code', 'image'),
        _option(c, Icons.keyboard_rounded, 'Enter a setup key', 'The code shown under the QR code', 'key'),
        _option(c, Icons.content_paste_rounded, 'Paste a setup link', 'A copied otpauth:// link', 'paste'),
        const SizedBox(height: 8),
      ]),
    ),
  );
  if (!context.mounted) return;
  switch (choice) {
    case 'scan':
      await scanAndAdd(context);
    case 'image':
      await _fromPicture(context);
    case 'key':
      await enterKey(context);
    case 'paste':
      await _fromClipboard(context);
  }
}

Widget _option(BuildContext c, IconData icon, String title, String sub, String value) => ListTile(
      leading: Icon(icon, color: Theme.of(c).colorScheme.primary),
      title: Text(title, style: const TextStyle(fontWeight: FontWeight.w600)),
      subtitle: Text(sub),
      onTap: () => Navigator.pop(c, value),
    );

Future<void> enterKey(BuildContext context) =>
    Navigator.push(context, MaterialPageRoute(builder: (_) => AccountScreen(account: OtpAccount(), isNew: true)));

Future<void> scanAndAdd(BuildContext context) async {
  final text = await Navigator.push<String>(context, MaterialPageRoute(builder: (_) => const ScanScreen()));
  if (text == null || !context.mounted) return;
  if (text == ScanScreen.enterKeyInstead) return enterKey(context);
  await _useText(context, text);
}

Future<void> _useText(BuildContext context, String text) async {
  final (account, error) = OtpUri.tryParse(text);
  if (account == null) {
    toast(context, error ?? "That QR code isn't a two-step sign-in setup code.");
    return;
  }
  await Navigator.push(context, MaterialPageRoute(builder: (_) => AccountScreen(account: account, isNew: true, found: true)));
}

Future<void> _fromPicture(BuildContext context) async {
  final r = await FilePicker.platform.pickFiles(type: FileType.image);
  final path = r?.files.single.path;
  if (path == null || !context.mounted) return;
  final controller = MobileScannerController(formats: const [BarcodeFormat.qrCode], autoStart: false);
  try {
    final capture = await controller.analyzeImage(path);
    final codes = capture?.barcodes.map((b) => b.rawValue).whereType<String>().toList() ?? [];
    if (!context.mounted) return;
    if (codes.isEmpty) {
      toast(context, 'No QR code found in that picture.');
      return;
    }
    await _useText(context, codes.firstWhere((c) => c.toLowerCase().startsWith('otpauth://'), orElse: () => codes.first));
  } catch (_) {
    if (context.mounted) toast(context, "IronHawk couldn't read that picture.");
  } finally {
    await controller.dispose();
  }
}

Future<void> _fromClipboard(BuildContext context) async {
  final text = (await Clipboard.getData('text/plain'))?.text?.trim() ?? '';
  if (!context.mounted) return;
  if (text.toLowerCase().startsWith('otpauth')) {
    await _useText(context, text);
  } else if ((Base32.clean(text)?.length ?? 0) >= 8) {
    await Navigator.push(context, MaterialPageRoute(builder: (_) => AccountScreen(account: OtpAccount(secret: text), isNew: true)));
  } else {
    toast(context, "The clipboard doesn't have a setup link or setup key in it.");
  }
}

/// The camera, looking for a setup QR code. Pops with the code's text.
class ScanScreen extends StatefulWidget {
  const ScanScreen({super.key});

  /// Popped when the person would rather type the setup key.
  static const enterKeyInstead = '\u0000enter-key';

  @override
  State<ScanScreen> createState() => _ScanScreenState();
}

class _ScanScreenState extends State<ScanScreen> {
  final _controller = MobileScannerController(formats: const [BarcodeFormat.qrCode], detectionSpeed: DetectionSpeed.noDuplicates);
  bool _done = false;

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  void _onDetect(BarcodeCapture capture) {
    if (_done) return;
    for (final b in capture.barcodes) {
      final v = b.rawValue;
      if (v == null) continue;
      _done = true;
      HapticFeedback.mediumImpact();
      Navigator.pop(context, v);
      return;
    }
  }

  @override
  Widget build(BuildContext context) {
    final size = MediaQuery.sizeOf(context);
    final box = size.width * 0.72;
    return Scaffold(
      backgroundColor: Colors.black,
      appBar: AppBar(
        backgroundColor: Colors.black,
        foregroundColor: Colors.white,
        title: const Text('Scan QR code', style: TextStyle(color: Colors.white, fontFamily: 'Bricolage', fontWeight: FontWeight.w700, fontSize: 22)),
        actions: [
          IconButton(tooltip: 'Flashlight', onPressed: () => _controller.toggleTorch(), icon: const Icon(Icons.flashlight_on_rounded)),
        ],
      ),
      body: Stack(children: [
        MobileScanner(
          controller: _controller,
          onDetect: _onDetect,
          errorBuilder: (c, e) => Center(
            child: Padding(
              padding: const EdgeInsets.all(32),
              child: Text(
                e.errorCode == MobileScannerErrorCode.permissionDenied
                    ? 'IronHawk needs the camera to scan QR codes. Allow it in Settings › Apps › IronHawk › Permissions, or go back and enter the setup key.'
                    : "The camera couldn't start. Go back and enter the setup key instead.",
                style: const TextStyle(color: Colors.white, height: 1.4),
                textAlign: TextAlign.center,
              ),
            ),
          ),
        ),
        Center(
          child: Container(
            width: box,
            height: box,
            decoration: BoxDecoration(border: Border.all(color: Hawk.ember, width: 3), borderRadius: BorderRadius.circular(24)),
          ),
        ),
        Positioned(
          left: 24,
          right: 24,
          bottom: 48,
          child: Column(mainAxisSize: MainAxisSize.min, children: [
            const Text('Point the camera at the QR code the site shows when you turn on two-step sign-in.',
                textAlign: TextAlign.center, style: TextStyle(color: Colors.white, fontSize: 15, height: 1.4)),
            const SizedBox(height: 14),
            TextButton(
              onPressed: () => Navigator.pop(context, ScanScreen.enterKeyInstead),
              child: const Text("Can't scan? Enter the setup key", style: TextStyle(color: Hawk.ember, fontWeight: FontWeight.w600)),
            ),
          ]),
        ),
      ]),
    );
  }
}

/// Add or edit an account: site, account, setup key (adding only), options, color and the live code.
class AccountScreen extends StatefulWidget {
  const AccountScreen({super.key, required this.account, required this.isNew, this.found = false, this.fixedTime});
  final OtpAccount account;
  final bool isNew;

  /// Filled in from a QR code or link.
  final bool found;
  final int? fixedTime;

  @override
  State<AccountScreen> createState() => _AccountScreenState();
}

class _AccountScreenState extends State<AccountScreen> {
  late final _issuer = TextEditingController(text: widget.account.issuer);
  late final _name = TextEditingController(text: widget.account.name);
  late final _secret = TextEditingController(text: widget.account.secret);
  late String _algorithm = Otp.normalizeAlgorithm(widget.account.algorithm);
  late int _digits = widget.account.digits;
  late int _period = widget.account.period;
  late String _color = widget.account.color;
  late bool _options = Otp.normalizeAlgorithm(widget.account.algorithm) != 'SHA1' || widget.account.digits != 6 || widget.account.period != 30;
  String? _error;
  Timer? _timer;

  @override
  void initState() {
    super.initState();
    if (widget.fixedTime == null) {
      _timer = Timer.periodic(const Duration(seconds: 1), (_) {
        if (mounted) setState(() {});
      });
    }
  }

  @override
  void dispose() {
    _timer?.cancel();
    super.dispose();
  }

  OtpAccount _current() => OtpAccount(
        id: widget.account.id,
        created: widget.account.created,
        issuer: _issuer.text,
        name: _name.text,
        secret: widget.isNew ? _secret.text : widget.account.secret,
        algorithm: _algorithm,
        digits: _digits,
        period: _period,
        color: _color,
      );

  Future<void> _save() async {
    final a = _current();
    final error = a.validate();
    final state = App.read(context);
    if (error != null) {
      setState(() => _error = error);
      return;
    }
    if (widget.isNew && state.contains(a)) {
      setState(() => _error = '${a.title} is already in IronHawk with this setup key.');
      return;
    }
    if (widget.isNew) {
      await state.add(a);
    } else {
      await state.update(a);
    }
    if (!mounted) return;
    Navigator.pop(context);
    toast(context, widget.isNew ? 'Added ${a.title}. Enter its code on the site to finish turning on two-step sign-in.' : 'Saved ${a.title}.');
  }

  @override
  Widget build(BuildContext context) {
    final cs = Theme.of(context).colorScheme;
    final a = _current();
    final now = widget.fixedTime ?? Otp.now();
    final keyOk = (Base32.clean(a.secret)?.length ?? 0) >= 8;
    final autoColor = Palette.forName(a.title);
    final shownColor = _color.isEmpty ? autoColor : _color;

    return Scaffold(
      appBar: AppBar(
        title: Text(widget.isNew ? 'Add account' : 'Edit ${widget.account.title}'),
        actions: [
          Padding(
            padding: const EdgeInsets.only(right: 12),
            child: FilledButton(style: FilledButton.styleFrom(minimumSize: const Size(0, 40)), onPressed: _save, child: Text(widget.isNew ? 'Add' : 'Save')),
          ),
        ],
      ),
      body: ListView(padding: const EdgeInsets.fromLTRB(16, 8, 16, 32), children: [
        if (widget.found)
          Container(
            margin: const EdgeInsets.only(bottom: 14),
            padding: const EdgeInsets.all(12),
            decoration: BoxDecoration(color: Hawk.positive.withValues(alpha: 0.12), borderRadius: BorderRadius.circular(12)),
            child: const Row(children: [
              Icon(Icons.check_circle_rounded, color: Hawk.positive, size: 20),
              SizedBox(width: 10),
              Expanded(child: Text('Found the setup code. Check the details, then add it.')),
            ]),
          ),
        if (_error != null)
          Container(
            margin: const EdgeInsets.only(bottom: 14),
            padding: const EdgeInsets.all(12),
            decoration: BoxDecoration(color: cs.error.withValues(alpha: 0.1), borderRadius: BorderRadius.circular(12), border: Border.all(color: cs.error)),
            child: Text(_error!, style: TextStyle(color: cs.error)),
          ),
        TextField(
          controller: _issuer,
          textCapitalization: TextCapitalization.words,
          decoration: const InputDecoration(labelText: 'Site or app', hintText: 'Like GitHub or Microsoft'),
          onChanged: (_) => setState(() {}),
        ),
        const SizedBox(height: 12),
        TextField(
          controller: _name,
          keyboardType: TextInputType.emailAddress,
          decoration: const InputDecoration(labelText: 'Account', hintText: 'Your username or email there'),
          onChanged: (_) => setState(() {}),
        ),
        if (widget.isNew) ...[
          const SizedBox(height: 12),
          TextField(
            controller: _secret,
            textCapitalization: TextCapitalization.characters,
            autocorrect: false,
            enableSuggestions: false,
            style: const TextStyle(letterSpacing: 1.2, fontFeatures: [FontFeature.tabularFigures()]),
            decoration: const InputDecoration(labelText: 'Setup key', hintText: 'Shown under the QR code, often in groups of four'),
            onChanged: (_) => setState(() {}),
          ),
          Align(
            alignment: Alignment.centerLeft,
            child: TextButton(onPressed: () => setState(() => _options = !_options), child: Text(_options ? 'Fewer options' : 'More options')),
          ),
          if (_options) ...[
            const Hint('Only change these if the site says to. Almost every site uses SHA1, 6 digits and 30 seconds.', padding: EdgeInsets.only(bottom: 12)),
            Row(children: [
              Expanded(child: _dropdown<String>('Algorithm', _algorithm, Otp.algorithms, (v) => _algorithm = v)),
              const SizedBox(width: 10),
              Expanded(child: _dropdown<int>('Digits', _digits, const [6, 7, 8], (v) => _digits = v)),
              const SizedBox(width: 10),
              Expanded(child: _dropdown<int>('Seconds', _period, {30, 60, 90, 120, _period}.toList()..sort(), (v) => _period = v)),
            ]),
            const SizedBox(height: 12),
          ],
        ],
        const SizedBox(height: 14),
        Text('Color', style: Theme.of(context).textTheme.titleSmall),
        const SizedBox(height: 8),
        Wrap(spacing: 8, runSpacing: 8, children: [
          for (final hex in Palette.colors)
            InkWell(
              customBorder: const CircleBorder(),
              onTap: () => setState(() => _color = hex),
              child: Container(
                width: 34,
                height: 34,
                decoration: BoxDecoration(
                  color: hexColor(hex),
                  shape: BoxShape.circle,
                  border: Border.all(color: hex.toUpperCase() == shownColor.toUpperCase() ? cs.onSurface : Colors.transparent, width: 2.5),
                ),
                child: hex.toUpperCase() == shownColor.toUpperCase() ? const Icon(Icons.check_rounded, color: Colors.white, size: 18) : null,
              ),
            ),
        ]),
        const SizedBox(height: 20),
        Container(
          padding: const EdgeInsets.fromLTRB(16, 14, 16, 14),
          decoration: BoxDecoration(color: cs.surfaceContainer, borderRadius: BorderRadius.circular(16)),
          child: Row(children: [
            Expanded(
              child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                Text('CODE RIGHT NOW', style: TextStyle(fontSize: 11.5, fontWeight: FontWeight.w600, color: cs.onSurfaceVariant, letterSpacing: 0.6)),
                const SizedBox(height: 4),
                Text(keyOk ? Otp.group(a.codeAt(now)) : '••• •••', style: codeStyle(context, 28)),
                const SizedBox(height: 2),
                Text(
                  !keyOk ? 'Shows here once the setup key is filled in.' : (widget.isNew ? 'Type this into the site to check it works.' : 'Unchanged by editing.'),
                  style: TextStyle(color: cs.onSurfaceVariant, fontSize: 12.5),
                ),
              ]),
            ),
            if (keyOk) CountdownRing(secondsLeft: Otp.secondsLeft(now, a.period), period: a.period),
          ]),
        ),
        if (!widget.isNew) ...[
          const SizedBox(height: 24),
          OutlinedButton.icon(
            style: OutlinedButton.styleFrom(foregroundColor: cs.error, side: BorderSide(color: cs.error.withValues(alpha: 0.5))),
            onPressed: () async {
              await deleteAccount(context, widget.account);
              if (context.mounted && !App.read(context).accounts.any((x) => x.id == widget.account.id)) Navigator.pop(context);
            },
            icon: const Icon(Icons.delete_outline_rounded),
            label: const Text('Delete account'),
          ),
        ],
      ]),
    );
  }

  Widget _dropdown<T>(String label, T value, List<T> items, void Function(T) set) => DropdownButtonFormField<T>(
        initialValue: value,
        decoration: InputDecoration(labelText: label, contentPadding: const EdgeInsets.symmetric(horizontal: 12, vertical: 12)),
        items: [for (final i in items) DropdownMenuItem(value: i, child: Text('$i'))],
        onChanged: (v) {
          if (v != null) setState(() => set(v));
        },
      );
}
