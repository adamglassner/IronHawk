import 'package:flutter/material.dart';

import '../app_state.dart';
import '../widgets.dart';

class SettingsScreen extends StatelessWidget {
  const SettingsScreen({super.key});

  @override
  Widget build(BuildContext context) {
    final state = App.of(context);
    final s = state.settings;
    final cs = Theme.of(context).colorScheme;

    Widget choice<T>(String title, String sub, T value, List<(T, String)> options, void Function(T) set) => ListTile(
          contentPadding: EdgeInsets.zero,
          title: Text(title),
          subtitle: Text(sub),
          trailing: DropdownButton<T>(
            value: value,
            underline: const SizedBox.shrink(),
            items: [for (final o in options) DropdownMenuItem(value: o.$1, child: Text(o.$2))],
            onChanged: (v) {
              if (v == null) return;
              set(v);
              state.saveSettings();
            },
          ),
        );

    return Scaffold(
      appBar: AppBar(title: const Text('Settings')),
      body: ListView(padding: const EdgeInsets.fromLTRB(16, 4, 16, 32), children: [
        SectionCard(title: 'Security', icon: Icons.shield_outlined, children: [
          SwitchListTile(
            contentPadding: EdgeInsets.zero,
            title: const Text('Lock IronHawk'),
            subtitle: const Text('Ask for your fingerprint, face or screen lock to see your codes.'),
            value: s.lock,
            onChanged: (on) async {
              if (on) {
                if (!await DeviceLock.available()) {
                  if (context.mounted) toast(context, 'Set up a screen lock on your phone first (Settings › Security).');
                  return;
                }
                if (!await DeviceLock.verify('Turn on the lock for IronHawk')) return;
              }
              s.lock = on;
              await state.saveSettings();
            },
          ),
          if (s.lock)
            choice('Lock after leaving', 'How long IronHawk can be in the background before it locks.', s.lockAfterMinutes,
                const [(0, 'Right away'), (1, '1 minute'), (5, '5 minutes'), (15, '15 minutes')], (v) => s.lockAfterMinutes = v),
          choice('Clear copied codes', 'Removes a copied code from the clipboard after a while.', s.clipboardSeconds,
              const [(15, '15 seconds'), (30, '30 seconds'), (60, '1 minute'), (0, 'Never')], (v) => s.clipboardSeconds = v),
        ]),
        const SizedBox(height: 14),
        SectionCard(title: 'Appearance', icon: Icons.palette_outlined, children: [
          const SizedBox(height: 4),
          SegmentedButton<String>(
            segments: const [
              ButtonSegment(value: 'system', label: Text('Phone')),
              ButtonSegment(value: 'light', label: Text('Light')),
              ButtonSegment(value: 'dark', label: Text('Dark')),
            ],
            selected: {s.theme},
            onSelectionChanged: (v) {
              s.theme = v.first;
              state.saveSettings();
            },
          ),
          const SizedBox(height: 4),
        ]),
        const SizedBox(height: 14),
        SectionCard(title: 'About IronHawk', icon: Icons.info_outline_rounded, children: [
          Text('IronHawk ${state.appVersion} for Android, the authenticator from Bytehawk Studio.'),
          const Hint(
            'Local only: IronHawk has no internet access at all. There is no account, no sync and no tracking. Your accounts are saved encrypted on this phone (AES-256-GCM, with the key in the Android Keystore), and codes are made here from each site\'s setup key (TOTP, RFC 6238). Screenshots of IronHawk are blocked and it is left out of phone backups, so keep your own backup (Backup & move).',
            padding: EdgeInsets.only(top: 8),
          ),
          Padding(padding: const EdgeInsets.only(top: 12), child: Text('© 2026 Bytehawk Studio', style: TextStyle(color: cs.onSurfaceVariant, fontSize: 12.5))),
        ]),
      ]),
    );
  }
}
