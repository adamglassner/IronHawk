import 'dart:convert';
import 'dart:typed_data';

import 'package:file_picker/file_picker.dart';
import 'package:flutter/material.dart';

import '../account.dart';
import '../secure.dart';
import '../widgets.dart';

/// Encrypted backups (shared with Windows), moving accounts, and setup links.
class BackupScreen extends StatelessWidget {
  const BackupScreen({super.key});

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('Backup & move')),
      body: ListView(padding: const EdgeInsets.fromLTRB(16, 4, 16, 32), children: [
        const Hint(
            'IronHawk keeps your accounts only on this phone and never uploads them. If the phone is lost or reset, a backup is how you get your codes back.',
            padding: EdgeInsets.only(bottom: 16)),
        SectionCard(title: 'Back up your accounts', icon: Icons.save_alt_rounded, children: [
          const Hint('Saves every account to one file, encrypted with a password you choose. Keep it somewhere safe. IronHawk for Windows and Android can both open it.'),
          const SizedBox(height: 14),
          FilledButton.icon(onPressed: () => _export(context), icon: const Icon(Icons.lock_rounded), label: const Text('Export backup')),
        ]),
        const SizedBox(height: 14),
        SectionCard(title: 'Restore or move accounts', icon: Icons.restore_rounded, children: [
          const Hint('Opens an IronHawk backup from this phone, another phone or a PC and adds its accounts. Accounts you already have are skipped.'),
          const SizedBox(height: 14),
          FilledButton.icon(onPressed: () => _import(context), icon: const Icon(Icons.folder_open_rounded), label: const Text('Import backup')),
        ]),
        const SizedBox(height: 14),
        const SectionCard(title: 'From your PC, one at a time', icon: Icons.computer_rounded, children: [
          Hint("In IronHawk for Windows, open an account's menu (⋯) and choose Show QR code. Then tap Add › Scan QR code here. Nothing is sent over the internet."),
        ]),
        const SizedBox(height: 14),
        SectionCard(title: 'Setup links (otpauth://)', icon: Icons.link_rounded, children: [
          const Hint('Import a text file of otpauth:// links, which most other authenticator apps can export. Exporting writes them unencrypted: delete the file afterwards.'),
          const SizedBox(height: 14),
          OutlinedButton.icon(onPressed: () => _importLinks(context), icon: const Icon(Icons.file_open_rounded), label: const Text('Import setup links')),
          const SizedBox(height: 10),
          OutlinedButton.icon(onPressed: () => _exportLinks(context), icon: const Icon(Icons.ios_share_rounded), label: const Text('Export setup links')),
        ]),
      ]),
    );
  }

  static Future<void> _export(BuildContext context) async {
    final state = App.read(context);
    if (state.accounts.isEmpty) {
      toast(context, 'There are no accounts to back up yet.');
      return;
    }
    String? json;
    final pw = await askPassword(
      context,
      title: 'Backup password',
      help: "The backup is encrypted with this password. You'll need it to restore the backup, so keep it somewhere safe.",
      action: 'Continue',
      isNew: true,
      check: (p) async {
        json = await Backup.create(List.of(state.accounts), p);
        return null;
      },
    );
    if (pw == null || json == null || !context.mounted) return;
    final now = DateTime.now();
    final date = '${now.year}-${now.month.toString().padLeft(2, '0')}-${now.day.toString().padLeft(2, '0')}';
    final path = await FilePicker.platform.saveFile(
      dialogTitle: 'Save IronHawk backup',
      fileName: 'IronHawk backup $date${Backup.extension}',
      bytes: Uint8List.fromList(utf8.encode(json!)),
    );
    if (path != null && context.mounted) toast(context, 'Backed up ${state.accounts.length} account${state.accounts.length == 1 ? '' : 's'}.');
  }

  static Future<String?> _pickText() async {
    final r = await FilePicker.platform.pickFiles(withData: true);
    final bytes = r?.files.single.bytes;
    if (bytes == null) return null;
    try {
      return utf8.decode(bytes);
    } catch (_) {
      return '';
    }
  }

  static Future<void> _import(BuildContext context) async {
    final text = await _pickText();
    if (text == null || !context.mounted) return;
    if (!Backup.isBackup(text)) {
      if (text.contains('otpauth://')) return _addLinks(context, text);
      toast(context, "That file isn't an IronHawk backup. Pick a .ironhawk file made with Export backup.");
      return;
    }
    List<OtpAccount>? found;
    final pw = await askPassword(
      context,
      title: 'Open backup',
      help: 'The password chosen when the backup was made.',
      action: 'Open',
      check: (p) async {
        try {
          found = await Backup.open(text, p);
          return null;
        } on WrongPasswordException catch (e) {
          return '$e';
        } on FormatException catch (e) {
          return e.message;
        }
      },
    );
    if (pw == null || found == null || !context.mounted) return;
    final (added, skipped) = await App.read(context).addMany(found!);
    if (context.mounted) _report(context, added, skipped);
  }

  static Future<void> _importLinks(BuildContext context) async {
    final text = await _pickText();
    if (text == null || !context.mounted) return;
    await _addLinks(context, text);
  }

  static Future<void> _addLinks(BuildContext context, String text) async {
    final (list, bad) = OtpUri.parseMany(text);
    if (list.isEmpty) {
      toast(context, bad > 0 ? "The file's setup links can't be used (like counter-based HOTP codes)." : "The file doesn't have any otpauth:// setup links in it.");
      return;
    }
    final (added, skipped) = await App.read(context).addMany(list);
    if (context.mounted) _report(context, added, skipped + bad);
  }

  static Future<void> _exportLinks(BuildContext context) async {
    final state = App.read(context);
    if (state.accounts.isEmpty) {
      toast(context, 'There are no accounts to export yet.');
      return;
    }
    final ok = await confirm(
      context,
      'Export without encryption?',
      "The file will hold every account's setup key in plain text. Anyone who opens it can make your codes. Use it only to move to another app, and delete it straight after. For a backup, use Export backup instead.",
      'Export anyway',
    );
    if (!ok || !context.mounted) return;
    final text = state.accounts.map((a) => a.toUri()).join('\n');
    final path = await FilePicker.platform.saveFile(dialogTitle: 'Export setup links', fileName: 'IronHawk setup links.txt', bytes: Uint8List.fromList(utf8.encode('$text\n')));
    if (path != null && context.mounted) toast(context, 'Exported ${state.accounts.length} setup links. Delete the file when you have finished with it.');
  }

  static void _report(BuildContext context, int added, int skipped) {
    var msg = switch (added) {
      0 => 'Nothing new: you already have ${skipped == 1 ? 'that account' : 'those accounts'}.',
      1 => 'Added 1 account.',
      _ => 'Added $added accounts.',
    };
    if (added > 0 && skipped > 0) msg += ' Skipped $skipped (already here or not usable).';
    toast(context, msg);
  }
}
