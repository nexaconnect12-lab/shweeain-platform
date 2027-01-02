import 'dart:convert';
import 'dart:io';

import 'package:flutter_test/flutter_test.dart';

/// Checks the string files themselves (FR-I18N-01): both languages have every
/// string, with the same placeholders, and Myanmar strings are in Myanmar.
void main() {
  Map<String, dynamic> read(String file) =>
      json.decode(File('lib/l10n/$file').readAsStringSync()) as Map<String, dynamic>;

  final en = read('app_en.arb');
  final my = read('app_my.arb');
  Iterable<String> keys(Map<String, dynamic> arb) => arb.keys.where((k) => !k.startsWith('@'));
  Set<String> placeholders(String text) => RegExp(r'\{(\w+)\}').allMatches(text).map((m) => m[1]!).toSet();

  // The names of the languages, and words the owner wants in English in the Myanmar app too (2026-12-28).
  const anyScript = {'languageEnglish', 'languageMyanmar', 'appearanceLight', 'appearanceDark'};
  final myanmarLetter = RegExp('[\u1000-\u109F]');
  final myanmarDigit = RegExp('[\u1040-\u1049]');

  test('both languages have exactly the same strings', () {
    expect(keys(my).toSet(), keys(en).toSet());
  });

  test('every string keeps the placeholders of the English one', () {
    for (final key in keys(en)) {
      expect(placeholders(my[key] as String), placeholders(en[key] as String), reason: key);
    }
  });

  test('no string is empty and Myanmar strings contain Myanmar script', () {
    for (final key in keys(en)) {
      expect((en[key] as String).trim(), isNotEmpty, reason: key);
      expect((my[key] as String).trim(), isNotEmpty, reason: key);
      if (!anyScript.contains(key)) {
        expect(myanmarLetter.hasMatch(my[key] as String), isTrue, reason: key);
      }
    }
  });

  test('English strings contain no Myanmar script except the language name', () {
    for (final key in keys(en).where((k) => k != 'languageMyanmar')) {
      expect(myanmarLetter.hasMatch(en[key] as String), isFalse, reason: key);
    }
  });

  test('numbers in strings use Latin digits (D-20 to confirm)', () {
    for (final key in keys(my)) {
      expect(myanmarDigit.hasMatch(my[key] as String), isFalse, reason: key);
    }
  });

  test('strings use only ASCII and Myanmar script, which the bundled font covers', () {
    // Symbols such as the approximate sign are missing from Noto Sans Myanmar
    // and showed as empty boxes in the golden images; write words instead.
    final allowed = RegExp('^[\u0020-\u007E\u1000-\u109F]*\$');
    for (final arb in [en, my]) {
      for (final key in keys(arb)) {
        expect(allowed.hasMatch(arb[key] as String), isTrue, reason: '$key: ${arb[key]}');
      }
    }
  });

  test('the files are stored as Unicode, never Zawgyi (ADR-0009)', () {
    // Zawgyi puts medials and vowel signs in code points that Unicode orders
    // differently; a Unicode string never starts a syllable with U+1031 (e).
    for (final key in keys(my)) {
      expect((my[key] as String).contains(RegExp(r'(^|\s)\u1031')), isFalse, reason: key);
    }
  });
}
