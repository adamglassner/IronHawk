import 'package:flutter/material.dart';

import '../theme.dart';
import '../widgets.dart';

/// Shown while IronHawk is locked. Asks for the fingerprint, face or screen lock straight away.
class LockScreen extends StatefulWidget {
  const LockScreen({super.key, this.autoPrompt = true});
  final bool autoPrompt;

  @override
  State<LockScreen> createState() => _LockScreenState();
}

class _LockScreenState extends State<LockScreen> {
  bool _busy = false;

  @override
  void initState() {
    super.initState();
    if (widget.autoPrompt) WidgetsBinding.instance.addPostFrameCallback((_) => _unlock());
  }

  Future<void> _unlock() async {
    if (_busy || !mounted) return;
    setState(() => _busy = true);
    await App.read(context).unlock();
    if (mounted) setState(() => _busy = false);
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      backgroundColor: Hawk.ink,
      body: SafeArea(
        child: Center(
          child: Padding(
            padding: const EdgeInsets.all(32),
            child: Column(mainAxisSize: MainAxisSize.min, children: [
              ClipRRect(borderRadius: BorderRadius.circular(20), child: Image.asset('assets/ironhawk.png', width: 88, height: 88)),
              const SizedBox(height: 22),
              const Text('IronHawk is locked', style: TextStyle(fontFamily: 'Bricolage', fontWeight: FontWeight.w700, fontSize: 26, color: Colors.white)),
              const SizedBox(height: 8),
              const Text('Unlock with your fingerprint, face or screen lock to see your codes.',
                  textAlign: TextAlign.center, style: TextStyle(color: Hawk.inkMuted, height: 1.4)),
              const SizedBox(height: 28),
              SizedBox(
                width: double.infinity,
                child: FilledButton.icon(
                  style: FilledButton.styleFrom(backgroundColor: Hawk.ember, foregroundColor: Colors.white),
                  onPressed: _busy ? null : _unlock,
                  icon: const Icon(Icons.fingerprint_rounded),
                  label: const Text('Unlock'),
                ),
              ),
            ]),
          ),
        ),
      ),
    );
  }
}
