import 'package:material_ui/material_ui.dart';

/// Whether the person has made text so large (1.5 times or more) that fixed bars and side-by-side layouts would leave
/// no room for the content (NFR-ACC-01). Screens then stack things and let bars scroll with the page.
bool isLargeText(BuildContext context) => MediaQuery.textScalerOf(context).scale(16) >= 24;
