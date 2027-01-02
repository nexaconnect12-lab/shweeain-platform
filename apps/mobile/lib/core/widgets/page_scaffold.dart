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
///
/// On a phone held sideways the keyboard can leave so little room that title and tabs would push the field being typed
/// in behind it. They step aside then, and are back as soon as the keyboard is closed.
class PageScaffold extends StatelessWidget {
  const PageScaffold({super.key, this.appBar, required this.body, this.bottomNavigationBar, this.floatingActionButton});

  final PreferredSizeWidget? appBar;
  final Widget body;
  final Widget? bottomNavigationBar;
  final Widget? floatingActionButton;

  /// What a page needs below its title for a field and its margins.
  static const _fieldRoom = 104.0;

  /// [height] is what the page was given: inside the tabs, the frame around them has already taken the keyboard off.
  bool _titleFits(BuildContext context, double height, double title) {
    // Asked for first, so that the page hears of the keyboard; inside the tabs its height changes instead.
    final free = height - MediaQuery.viewInsetsOf(context).bottom - MediaQuery.paddingOf(context).top;
    return View.of(context).viewInsets.bottom == 0 || free - title >= _fieldRoom;
  }

  @override
  Widget build(BuildContext context) => LayoutBuilder(
    builder: (context, page) => _scaffold(switch (appBar) {
      final bar? when !_titleFits(context, page.maxHeight, bar.preferredSize.height) =>
        // Still as tall as the clock, which the page would otherwise lie under.
        const PreferredSize(preferredSize: Size.zero, child: SizedBox.expand()),
      final bar => bar,
    }),
  );

  Widget _scaffold(PreferredSizeWidget? appBar) => Scaffold(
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
