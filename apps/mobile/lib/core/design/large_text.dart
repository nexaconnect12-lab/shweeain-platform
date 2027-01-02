import 'dart:math' as math;

import 'package:material_ui/material_ui.dart';

import 'tokens.dart';

/// Whether the person has made text so large (1.5 times or more) that fixed bars and side-by-side layouts would leave
/// no room for the content (NFR-ACC-01). Screens then stack things and let bars scroll with the page.
bool isLargeText(BuildContext context) => MediaQuery.textScalerOf(context).scale(16) >= 24;

/// The height a [Tab] needs for its word. Flutter's own is fixed, and cuts the word when the person has made text large;
/// Myanmar, with its taller lines, sooner.
double tabHeight(BuildContext context) {
  final style = Theme.of(context).textTheme.titleSmall!;
  final line = MediaQuery.textScalerOf(context).scale(style.fontSize!) * (style.height ?? 1.5);
  return math.max(46, line + Space.m);
}
