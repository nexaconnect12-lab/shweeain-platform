import 'package:material_ui/material_ui.dart';

import '../design/tokens.dart';
import 'empty_picture.dart';

/// A centred message for screens without content. Scrolls when large text
/// does not fit.
class EmptyState extends StatelessWidget {
  const EmptyState({
    super.key,
    required this.icon,
    required this.title,
    required this.message,
    this.action,
    this.scene = EmptyScene.house,
  });

  final IconData icon;
  final String title;
  final String message;
  final Widget? action;
  final EmptyScene scene;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);

    return LayoutBuilder(
      builder: (context, constraints) => SingleChildScrollView(
        padding: const EdgeInsets.all(Space.xl),
        child: ConstrainedBox(
          constraints: BoxConstraints(
            minHeight: constraints.hasBoundedHeight ? constraints.maxHeight - 2 * Space.xl : 0,
          ),
          child: Center(
            child: Column(
              mainAxisSize: MainAxisSize.min,
              children: [
                EmptyPicture(icon: icon, scene: scene),
                const SizedBox(height: Space.l),
                Semantics(
                  header: true,
                  child: Text(title, style: theme.textTheme.titleLarge, textAlign: TextAlign.center),
                ),
                const SizedBox(height: Space.s),
                Text(
                  message,
                  style: theme.textTheme.bodyMedium?.copyWith(color: theme.colorScheme.onSurfaceVariant),
                  textAlign: TextAlign.center,
                ),
                if (action != null) ...[const SizedBox(height: Space.xl), action!],
              ],
            ),
          ),
        ),
      ),
    );
  }
}
