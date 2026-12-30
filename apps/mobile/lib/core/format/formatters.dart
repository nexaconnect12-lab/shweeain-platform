import 'package:intl/intl.dart';

/// Number, money, distance and date formatting.
///
/// Digits are Latin (0-9) in both languages, like the S$ amounts people see
/// elsewhere in Singapore. Month names follow the language. The choice of
/// digits waits for the native-speaker review (D-20).
abstract final class Formatters {
  static const _currencySymbols = {'SGD': r'S$'};

  /// `S$` for SGD; other currencies use their code.
  static String currencySymbol(String currency) => _currencySymbols[currency] ?? currency;

  /// `S$900`, or `S$899.50` when the amount has cents.
  static String money(num amount, {String currency = 'SGD'}) {
    final symbol = _currencySymbols[currency] ?? '$currency ';
    final whole = amount == amount.roundToDouble();
    return NumberFormat.currency(locale: 'en_SG', symbol: symbol, decimalDigits: whole ? 0 : 2).format(amount);
  }

  /// `2`, `1.5` or `42.25`: up to two decimals, no trailing zeros.
  static String decimal(num value) => NumberFormat('#,##0.##', 'en').format(value);

  /// `450` or `1,250`.
  static String meters(int meters) => NumberFormat.decimalPattern('en').format(meters);

  /// `1.3` (one decimal).
  static String kilometres(int meters) => NumberFormat('0.0', 'en').format(meters / 1000);

  /// `Jan 5, 2027` in English, Myanmar month name with Latin digits in Myanmar.
  static String date(DateTime date, String localeName) =>
      (DateFormat.yMMMd(localeName)..useNativeDigits = false).format(date);

  /// The clock "Available now" goes by; tests set it.
  static DateTime Function() clock = DateTime.now;

  /// Whether a move-in date is today or has passed.
  static bool isNow(DateTime availableFrom) => !availableFrom.isAfter(clock());

  /// `14:05`, 24-hour, Latin digits in both languages.
  static String time(DateTime date, String localeName) =>
      (DateFormat.Hm(localeName)..useNativeDigits = false).format(date);
}
