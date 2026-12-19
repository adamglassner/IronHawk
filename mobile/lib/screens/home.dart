import 'dart:async';

import 'package:flutter/material.dart';

import '../account.dart';
import '../app_state.dart';
import '../otp.dart';
import '../theme.dart';
import '../widgets.dart';
import 'add.dart';
import 'backup.dart';
import 'settings.dart';

/// The codes: a Hawkline header with search, then a card per account. Tap a card to copy its code.
class HomeScreen extends StatefulWidget {
  const HomeScreen({super.key, this.fixedTime});

  /// Screenshots and tests can freeze the clock.
  final int? fixedTime;

  @override
  State<HomeScreen> createState() => _HomeScreenState();
}

class _HomeScreenState extends State<HomeScreen> {
  Timer? _timer;
  String _query = '';
  final _search = TextEditingController();
  String? _copiedId;
  Timer? _copiedTimer;

  int get _now => widget.fixedTime ?? Otp.now();

  @override
  void initState() {
    super.initState();
    if (widget.fixedTime == null) {
      _timer = Timer.periodic(const Duration(milliseconds: 500), (_) {
        if (mounted) setState(() {});
      });
    }
    WidgetsBinding.instance.addPostFrameCallback((_) => _showLoadError());
  }

  @override
  void dispose() {
    _timer?.cancel();
    _copiedTimer?.cancel();
    _search.dispose();
    super.dispose();
  }

  void _showLoadError() {
    final state = App.read(context);
    final e = state.loadError;
    if (e == null || !mounted) return;
    state.loadError = null;
    showDialog<void>(
      context: context,
      builder: (c) => AlertDialog(
        title: const Text("Couldn't open your accounts"),
        content: Text(e),
        actions: [FilledButton(onPressed: () => Navigator.pop(c), child: const Text('OK'))],
      ),
    );
  }

  Future<void> _copy(OtpAccount a) async {
    final state = App.read(context);
    await SecureClipboard.copy(a.codeAt(_now), state.settings.clipboardSeconds);
    if (!mounted) return;
    setState(() => _copiedId = a.id);
    _copiedTimer?.cancel();
    _copiedTimer = Timer(const Duration(milliseconds: 1600), () {
      if (mounted) setState(() => _copiedId = null);
    });
    final secs = state.settings.clipboardSeconds;
    toast(context, secs > 0 ? "Copied ${a.title}'s code. It clears from the clipboard in $secs seconds." : "Copied ${a.title}'s code.");
  }

  Future<void> _menu(OtpAccount a) async {
    final choice = await showModalBottomSheet<String>(
      context: context,
      builder: (c) => SafeArea(
        child: Column(mainAxisSize: MainAxisSize.min, children: [
          ListTile(leading: Monogram(a, size: 36), title: Text(a.title, style: const TextStyle(fontWeight: FontWeight.w600)), subtitle: a.subtitle.isEmpty ? null : Text(a.subtitle)),
          const Divider(height: 1),
          ListTile(leading: const Icon(Icons.copy_rounded), title: const Text('Copy code'), onTap: () => Navigator.pop(c, 'copy')),
          ListTile(leading: const Icon(Icons.edit_rounded), title: const Text('Edit'), onTap: () => Navigator.pop(c, 'edit')),
          ListTile(
            leading: Icon(Icons.delete_outline_rounded, color: Theme.of(c).colorScheme.error),
            title: Text('Delete', style: TextStyle(color: Theme.of(c).colorScheme.error)),
            onTap: () => Navigator.pop(c, 'delete'),
          ),
          const SizedBox(height: 8),
        ]),
      ),
    );
    if (!mounted) return;
    switch (choice) {
      case 'copy':
        await _copy(a);
      case 'edit':
        await Navigator.push(context, MaterialPageRoute(builder: (_) => AccountScreen(account: a.copy(), isNew: false)));
      case 'delete':
        await deleteAccount(context, a);
    }
  }

  @override
  Widget build(BuildContext context) {
    final state = App.of(context);
    final cs = Theme.of(context).colorScheme;
    final list = state.sorted(_query);
    final now = _now;
    final total = state.accounts.length;

    return Scaffold(
      floatingActionButton: total == 0
          ? null
          : FloatingActionButton.extended(
              onPressed: () => startAdd(context),
              icon: const Icon(Icons.qr_code_scanner_rounded),
              label: const Text('Add', style: TextStyle(fontWeight: FontWeight.w600)),
            ),
      body: CustomScrollView(slivers: [
        SliverToBoxAdapter(child: _header(context, state, total, list.length)),
        if (total == 0)
          const SliverToBoxAdapter(child: _Welcome())
        else if (list.isEmpty)
          SliverToBoxAdapter(
            child: Padding(
              padding: const EdgeInsets.all(32),
              child: Column(children: [
                Icon(Icons.search_off_rounded, size: 40, color: cs.onSurfaceVariant),
                const SizedBox(height: 12),
                Text('No accounts match “$_query”', style: Theme.of(context).textTheme.titleMedium),
                const Hint('Search looks at site names and account names.', padding: EdgeInsets.only(top: 6)),
              ]),
            ),
          )
        else
          SliverPadding(
            padding: const EdgeInsets.fromLTRB(16, 16, 16, 96),
            sliver: SliverList.separated(
              itemCount: list.length,
              separatorBuilder: (_, __) => const SizedBox(height: 12),
              itemBuilder: (c, i) => _CodeCard(
                account: list[i],
                now: now,
                copied: _copiedId == list[i].id,
                onTap: () => _copy(list[i]),
                onMenu: () => _menu(list[i]),
              ),
            ),
          ),
      ]),
    );
  }

  Widget _header(BuildContext context, AppState state, int total, int shown) {
    return Container(
      decoration: const BoxDecoration(color: Hawk.ink, borderRadius: BorderRadius.vertical(bottom: Radius.circular(28))),
      child: SafeArea(
        bottom: false,
        child: Padding(
          padding: const EdgeInsets.fromLTRB(20, 10, 8, 18),
          child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Row(children: [
              ClipRRect(borderRadius: BorderRadius.circular(9), child: Image.asset('assets/ironhawk.png', width: 34, height: 34)),
              const SizedBox(width: 10),
              const Expanded(child: Text('IronHawk', style: TextStyle(fontFamily: 'Bricolage', fontWeight: FontWeight.w700, fontSize: 24, color: Colors.white))),
              if (state.settings.lock)
                IconButton(tooltip: 'Lock', onPressed: state.lockNow, icon: const Icon(Icons.lock_outline_rounded, color: Colors.white)),
              PopupMenuButton<String>(
                tooltip: 'More',
                icon: const Icon(Icons.more_vert_rounded, color: Colors.white),
                onSelected: (v) async {
                  if (v == 'backup') await Navigator.push(context, MaterialPageRoute(builder: (_) => const BackupScreen()));
                  if (v == 'settings' && context.mounted) await Navigator.push(context, MaterialPageRoute(builder: (_) => const SettingsScreen()));
                  if (v == 'sort') {
                    state.settings.sort = state.settings.sort == 'added' ? 'name' : 'added';
                    await state.saveSettings();
                  }
                },
                itemBuilder: (_) => [
                  PopupMenuItem(value: 'sort', child: Text(state.settings.sort == 'added' ? 'Sort A to Z' : 'Sort newest first')),
                  const PopupMenuItem(value: 'backup', child: Text('Backup & move')),
                  const PopupMenuItem(value: 'settings', child: Text('Settings')),
                ],
              ),
            ]),
            Padding(
              padding: const EdgeInsets.fromLTRB(2, 6, 12, 14),
              child: Row(children: [
                const Icon(Icons.shield_outlined, size: 15, color: Hawk.ember),
                const SizedBox(width: 6),
                Expanded(
                  child: Text(
                    total == 0
                        ? 'Codes for two-step sign-in, made on this phone'
                        : _query.isEmpty
                            ? '$total account${total == 1 ? '' : 's'} · only on this phone · tap to copy'
                            : '$shown of $total accounts',
                    style: const TextStyle(color: Hawk.inkMuted, fontSize: 13),
                  ),
                ),
              ]),
            ),
            if (total > 0)
              Padding(
                padding: const EdgeInsets.only(right: 12),
                child: TextField(
                  controller: _search,
                  onChanged: (v) => setState(() => _query = v),
                  style: const TextStyle(color: Colors.white),
                  cursorColor: Colors.white,
                  decoration: InputDecoration(
                    hintText: 'Search accounts',
                    hintStyle: const TextStyle(color: Hawk.inkMuted),
                    prefixIcon: const Icon(Icons.search_rounded, color: Hawk.inkMuted),
                    suffixIcon: _query.isEmpty
                        ? null
                        : IconButton(
                            icon: const Icon(Icons.close_rounded, color: Hawk.inkMuted),
                            onPressed: () => setState(() {
                              _search.clear();
                              _query = '';
                            }),
                          ),
                    filled: true,
                    fillColor: Hawk.inkSoft,
                    isDense: true,
                    border: OutlineInputBorder(borderRadius: BorderRadius.circular(14), borderSide: BorderSide.none),
                    enabledBorder: OutlineInputBorder(borderRadius: BorderRadius.circular(14), borderSide: BorderSide.none),
                    focusedBorder: OutlineInputBorder(borderRadius: BorderRadius.circular(14), borderSide: const BorderSide(color: Hawk.ember, width: 1.4)),
                  ),
                ),
              ),
          ]),
        ),
      ),
    );
  }
}

class _CodeCard extends StatelessWidget {
  const _CodeCard({required this.account, required this.now, required this.copied, required this.onTap, required this.onMenu});
  final OtpAccount account;
  final int now;
  final bool copied;
  final VoidCallback onTap, onMenu;

  @override
  Widget build(BuildContext context) {
    final cs = Theme.of(context).colorScheme;
    final left = Otp.secondsLeft(now, account.period);
    final code = account.codeAt(now);
    final soon = left <= 8;
    return Card(
      clipBehavior: Clip.antiAlias,
      child: InkWell(
        onTap: onTap,
        onLongPress: onMenu,
        child: Padding(
          padding: const EdgeInsets.fromLTRB(16, 14, 6, 14),
          child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Row(children: [
              Monogram(account, size: 40),
              const SizedBox(width: 12),
              Expanded(
                child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                  Text(account.title, maxLines: 1, overflow: TextOverflow.ellipsis, style: const TextStyle(fontWeight: FontWeight.w600, fontSize: 16)),
                  if (account.subtitle.isNotEmpty)
                    Text(account.subtitle, maxLines: 1, overflow: TextOverflow.ellipsis, style: TextStyle(color: cs.onSurfaceVariant, fontSize: 13)),
                ]),
              ),
              IconButton(tooltip: 'More', onPressed: onMenu, icon: Icon(Icons.more_horiz_rounded, color: cs.onSurfaceVariant)),
            ]),
            Padding(
              padding: const EdgeInsets.fromLTRB(0, 10, 10, 0),
              child: Row(children: [
                Expanded(child: Text(Otp.group(code), style: codeStyle(context, account.digits > 6 ? 29 : 32))),
                CountdownRing(secondsLeft: left, period: account.period),
              ]),
            ),
            SizedBox(
              height: 22,
              child: Align(
                alignment: Alignment.centerLeft,
                child: copied
                    ? Container(
                        padding: const EdgeInsets.symmetric(horizontal: 9, vertical: 2),
                        decoration: BoxDecoration(color: Hawk.positive.withValues(alpha: 0.14), borderRadius: BorderRadius.circular(10)),
                        child: const Row(mainAxisSize: MainAxisSize.min, children: [
                          Icon(Icons.check_rounded, size: 14, color: Hawk.positive),
                          SizedBox(width: 4),
                          Text('Copied', style: TextStyle(color: Hawk.positive, fontWeight: FontWeight.w600, fontSize: 12.5)),
                        ]),
                      )
                    : Text(
                        soon
                            ? 'Next  ${Otp.group(account.codeAt(now + account.period))}'
                            : account.period != 30
                                ? 'New code every ${account.period} seconds'
                                : '',
                        style: TextStyle(color: cs.onSurfaceVariant, fontSize: 12.5, fontFeatures: const [FontFeature.tabularFigures()]),
                      ),
              ),
            ),
          ]),
        ),
      ),
    );
  }
}

class _Welcome extends StatelessWidget {
  const _Welcome();

  @override
  Widget build(BuildContext context) {
    const steps = [
      'On the site, turn on two-step sign-in with an authenticator app.',
      'Tap Scan QR code and point the camera at the QR code it shows.',
      'Type the code IronHawk shows back into the site to finish.',
    ];
    return Padding(
      padding: const EdgeInsets.fromLTRB(16, 20, 16, 24),
      child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
        Text('Add your first account', style: Theme.of(context).textTheme.headlineSmall),
        const Hint('IronHawk makes the six-digit codes sites ask for when you sign in with two-step verification. Everything stays on this phone.',
            padding: EdgeInsets.only(top: 6, bottom: 18)),
        for (var i = 0; i < steps.length; i++)
          Padding(
            padding: const EdgeInsets.only(bottom: 12),
            child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
              Container(
                width: 26,
                height: 26,
                alignment: Alignment.center,
                decoration: BoxDecoration(color: Hawk.emberOf(context), shape: BoxShape.circle),
                child: Text('${i + 1}', style: const TextStyle(color: Colors.white, fontWeight: FontWeight.w700)),
              ),
              const SizedBox(width: 12),
              Expanded(child: Padding(padding: const EdgeInsets.only(top: 3), child: Text(steps[i], style: const TextStyle(height: 1.35)))),
            ]),
          ),
        const SizedBox(height: 12),
        FilledButton.icon(onPressed: () => scanAndAdd(context), icon: const Icon(Icons.qr_code_scanner_rounded), label: const Text('Scan QR code')),
        const SizedBox(height: 10),
        OutlinedButton.icon(onPressed: () => enterKey(context), icon: const Icon(Icons.keyboard_rounded), label: const Text('Enter a setup key')),
        const SizedBox(height: 10),
        OutlinedButton.icon(
          onPressed: () => Navigator.push(context, MaterialPageRoute(builder: (_) => const BackupScreen())),
          icon: const Icon(Icons.restore_rounded),
          label: const Text('Restore a backup'),
        ),
      ]),
    );
  }
}

Future<void> deleteAccount(BuildContext context, OtpAccount a) async {
  final ok = await confirm(
    context,
    'Delete ${a.title}?',
    'IronHawk will stop making codes for ${a.title}${a.subtitle.isEmpty ? '' : ' (${a.subtitle})'}. '
        "If two-step sign-in is still on for this site, you'll need another way to sign in, like its backup codes. "
        'Turn it off on the site first, or make sure you have a backup.',
    'Delete',
  );
  if (!ok || !context.mounted) return;
  await App.read(context).remove(a);
  if (context.mounted) toast(context, 'Deleted ${a.title}.');
}
