import 'dart:math' as math;

import 'package:flutter/foundation.dart' show defaultTargetPlatform;
import 'package:material_ui/material_ui.dart';

import '../design/tokens.dart';

/// Keeps [child] clear of what the phone puts at the sides of the screen: the notch of a phone held sideways, or the
/// column with camera and clock of the iPhone Duo. A list only does this at its top and bottom.
///
/// Pages have their own margin of [Space.l], which counts, so that texts end exactly where the free part ends.
class SideSpace extends StatelessWidget {
  const SideSpace({super.key, required this.child});

  final Widget child;

  @override
  Widget build(BuildContext context) {
    final sides = MediaQuery.paddingOf(context);
    // Always the same widgets, also without anything at the sides: what was typed or scrolled survives turning the phone.
    return Padding(
      padding: EdgeInsets.only(left: math.max(0, sides.left - Space.l), right: math.max(0, sides.right - Space.l)),
      child: MediaQuery.removePadding(context: context, removeLeft: true, removeRight: true, child: child),
    );
  }
}

/// The [Scaffold] of a page: its content and bottom bar have [SideSpace], colours still reach the edge of the screen.
class PageScaffold extends StatelessWidget {
  const PageScaffold({super.key, this.appBar, required this.body, this.bottomNavigationBar, this.floatingActionButton});

  final PreferredSizeWidget? appBar;
  final Widget body;
  final Widget? bottomNavigationBar;
  final Widget? floatingActionButton;

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: appBar,
    body: SideSpace(child: body),
    bottomNavigationBar: switch (bottomNavigationBar) {
      final bar? => SideSpace(child: bar),
      null => null,
    },
    floatingActionButton: floatingActionButton,
  );
}

/// Spreads the tabs over the whole width where only the top corner is taken: the iPhone Duo held upright and folded.
/// iOS reports its column as free space over the full height. Held sideways the camera can be beside the tabs, so
/// they keep their distance there.
class FullWidthTabs extends StatelessWidget {
  const FullWidthTabs({super.key, required this.child});

  final Widget child;

  @override
  Widget build(BuildContext context) {
    final sides = MediaQuery.paddingOf(context);
    final cornerOnly =
        defaultTargetPlatform == TargetPlatform.iOS &&
        MediaQuery.orientationOf(context) == Orientation.portrait &&
        (sides.left == 0) != (sides.right == 0);
    return MediaQuery.removePadding(context: context, removeLeft: cornerOnly, removeRight: cornerOnly, child: child);
  }
}
