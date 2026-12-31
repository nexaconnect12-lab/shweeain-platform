import 'package:material_ui/material_ui.dart';

/// Lifts a page's bottom bar above the keyboard. A [Scaffold] shortens its body for the keyboard, but leaves its
/// `bottomNavigationBar` behind it. Pages inside the tabs do not need it: the frame around them makes the room.
///
/// Where the keyboard leaves little room (a phone held sideways, very large text), the bar would cover what the page
/// shows while typing, such as the station just found. It is hidden there until the keyboard is closed; lists on such
/// pages close it when they are dragged, as the number keyboard of the iPhone has no key for that.
class AboveKeyboard extends StatelessWidget {
  const AboveKeyboard({super.key, required this.child});

  final Widget child;

  /// What a page needs above the keyboard for its title, a field, one result and the bar.
  static double _roomNeeded(BuildContext context) => 160 + MediaQuery.textScalerOf(context).scale(100);

  @override
  Widget build(BuildContext context) {
    final keyboard = MediaQuery.viewInsetsOf(context).bottom;
    final room = MediaQuery.sizeOf(context).height - keyboard;
    return Visibility(
      visible: keyboard == 0 || room >= _roomNeeded(context),
      // The number of rooms is not asked for again when the bar comes back.
      maintainState: true,
      child: Padding(
        padding: EdgeInsets.only(bottom: keyboard),
        child: child,
      ),
    );
  }
}
