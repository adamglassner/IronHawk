import 'package:flutter/material.dart';

/// Hawkline colors, the same as IronHawk for Windows (steel blue with ember).
class Hawk {
  static const ink = Color(0xFF142030); // sidebar / header
  static const inkSoft = Color(0xFF1D2B3E);
  static const inkMuted = Color(0xFFA7B6CA);
  static const accent = Color(0xFF2F64C8);
  static const accentDark = Color(0xFF6C9CF2);
  static const ember = Color(0xFFF28C3B);
  static const emberDark = Color(0xFFF7A25E);
  static const danger = Color(0xFFCF3048);
  static const dangerDark = Color(0xFFFF6F84);
  static const warn = Color(0xFFB4690E);
  static const positive = Color(0xFF1A7F52);
  static const codeLight = Color(0xFF1C3F86);
  static const codeDark = Color(0xFFC9DAFF);

  static Color code(BuildContext c) => Theme.of(c).brightness == Brightness.dark ? codeDark : codeLight;
  static Color emberOf(BuildContext c) => Theme.of(c).brightness == Brightness.dark ? emberDark : ember;
  static Color dangerOf(BuildContext c) => Theme.of(c).brightness == Brightness.dark ? dangerDark : danger;
}

Color hexColor(String hex, [Color fallback = const Color(0xFF5A6B7E)]) {
  final h = hex.replaceFirst('#', '');
  final v = int.tryParse(h.length == 6 ? 'FF$h' : h, radix: 16);
  return v == null ? fallback : Color(v);
}

ThemeData hawkTheme(Brightness b) {
  final dark = b == Brightness.dark;
  final scheme = ColorScheme.fromSeed(seedColor: Hawk.accent, brightness: b).copyWith(
    primary: dark ? Hawk.accentDark : Hawk.accent,
    onPrimary: dark ? const Color(0xFF0A1A33) : Colors.white,
    primaryContainer: dark ? const Color(0xFF1A2A44) : const Color(0xFFE0EAFB),
    onPrimaryContainer: dark ? const Color(0xFFD6E3FF) : const Color(0xFF0F2C66),
    secondary: dark ? Hawk.emberDark : Hawk.ember,
    surface: dark ? const Color(0xFF161D27) : Colors.white,
    surfaceContainerLowest: dark ? const Color(0xFF0E131A) : const Color(0xFFF3F6FA),
    surfaceContainerLow: dark ? const Color(0xFF121820) : const Color(0xFFF3F6FA),
    surfaceContainer: dark ? const Color(0xFF1C2531) : const Color(0xFFE9EEF5),
    surfaceContainerHigh: dark ? const Color(0xFF253041) : const Color(0xFFDFE6EF),
    onSurface: dark ? const Color(0xFFE8EEF6) : const Color(0xFF111C2B),
    onSurfaceVariant: dark ? const Color(0xFF9AA9BC) : const Color(0xFF5A6A7E),
    outlineVariant: dark ? const Color(0xFF2A3646) : const Color(0xFFD6DFEA),
    error: dark ? Hawk.dangerDark : Hawk.danger,
  );
  final text = ThemeData(brightness: b).textTheme.apply(fontFamily: 'InstrumentSans', bodyColor: scheme.onSurface, displayColor: scheme.onSurface);
  return ThemeData(
    useMaterial3: true,
    colorScheme: scheme,
    brightness: b,
    fontFamily: 'InstrumentSans',
    textTheme: text.copyWith(
      headlineMedium: text.headlineMedium?.copyWith(fontFamily: 'Bricolage', fontWeight: FontWeight.w800, letterSpacing: -0.4),
      headlineSmall: text.headlineSmall?.copyWith(fontFamily: 'Bricolage', fontWeight: FontWeight.w700, letterSpacing: -0.2),
      titleLarge: text.titleLarge?.copyWith(fontWeight: FontWeight.w700),
      titleMedium: text.titleMedium?.copyWith(fontWeight: FontWeight.w600),
    ),
    scaffoldBackgroundColor: scheme.surfaceContainerLowest,
    appBarTheme: AppBarTheme(
      backgroundColor: scheme.surfaceContainerLowest,
      surfaceTintColor: Colors.transparent,
      elevation: 0,
      scrolledUnderElevation: 0.5,
      titleTextStyle: TextStyle(fontFamily: 'Bricolage', fontWeight: FontWeight.w700, fontSize: 22, color: scheme.onSurface),
    ),
    cardTheme: CardThemeData(
      color: scheme.surface,
      elevation: 0,
      margin: EdgeInsets.zero,
      shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(18), side: BorderSide(color: scheme.outlineVariant)),
    ),
    inputDecorationTheme: InputDecorationTheme(
      filled: true,
      fillColor: scheme.surface,
      border: OutlineInputBorder(borderRadius: BorderRadius.circular(14), borderSide: BorderSide(color: scheme.outlineVariant)),
      enabledBorder: OutlineInputBorder(borderRadius: BorderRadius.circular(14), borderSide: BorderSide(color: scheme.outlineVariant)),
      focusedBorder: OutlineInputBorder(borderRadius: BorderRadius.circular(14), borderSide: BorderSide(color: scheme.primary, width: 1.6)),
      contentPadding: const EdgeInsets.symmetric(horizontal: 16, vertical: 14),
    ),
    filledButtonTheme: FilledButtonThemeData(
      style: FilledButton.styleFrom(
        minimumSize: const Size(0, 50),
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(14)),
        textStyle: const TextStyle(fontFamily: 'InstrumentSans', fontWeight: FontWeight.w600, fontSize: 15.5),
      ),
    ),
    outlinedButtonTheme: OutlinedButtonThemeData(
      style: OutlinedButton.styleFrom(
        minimumSize: const Size(0, 50),
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(14)),
        side: BorderSide(color: scheme.outlineVariant),
        textStyle: const TextStyle(fontFamily: 'InstrumentSans', fontWeight: FontWeight.w600, fontSize: 15.5),
      ),
    ),
    floatingActionButtonTheme: FloatingActionButtonThemeData(
      backgroundColor: scheme.primary,
      foregroundColor: scheme.onPrimary,
      shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(18)),
    ),
    bottomSheetTheme: BottomSheetThemeData(backgroundColor: scheme.surface, surfaceTintColor: Colors.transparent, showDragHandle: true),
    dialogTheme: DialogThemeData(backgroundColor: scheme.surface, surfaceTintColor: Colors.transparent, shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(24))),
    snackBarTheme: const SnackBarThemeData(behavior: SnackBarBehavior.floating, backgroundColor: Hawk.ink),
    listTileTheme: const ListTileThemeData(contentPadding: EdgeInsets.symmetric(horizontal: 16)),
  );
}
