import 'package:material_ui/material_ui.dart';

/// Lifts a page's bottom bar above the keyboard. A [Scaffold] shortens its body for the keyboard, but leaves its
/// `bottomNavigationBar` behind it. Pages inside the tabs do not need it: the frame around them makes the room.
class AboveKeyboard extends StatelessWidget {
  const AboveKeyboard({super.key, required this.child});

  final Widget child;

  @override
  Widget build(BuildContext context) => Padding(
    padding: EdgeInsets.only(bottom: MediaQuery.viewInsetsOf(context).bottom),
    child: child,
  );
}
