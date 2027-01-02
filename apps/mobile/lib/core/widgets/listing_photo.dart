import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../l10n/generated/app_localizations.dart';
import '../api/api_config.dart';
import '../api/photo_store.dart';
import '../design/tokens.dart';

/// The sizes the API serves (ADR-0013): longest side 320, 800 and 1600 pixels.
enum PhotoSize { thumb, medium, large }

/// A public photo of a listing, filling its box. One that cannot be loaded shows a placeholder, never an error.
class ListingPhoto extends ConsumerWidget {
  const ListingPhoto({super.key, required this.id, required this.size, this.fit = BoxFit.cover, this.meanwhile});

  final String id;
  final PhotoSize size;
  final BoxFit fit;

  /// Shown until the photo is there, and instead of one that cannot be loaded.
  final Widget? meanwhile;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final base = ref.watch(apiConfigProvider).apiBaseUrl;
    final scheme = Theme.of(context).colorScheme;
    Widget placeholder(IconData icon) => ColoredBox(
      color: fit == BoxFit.cover ? scheme.surfaceContainerHighest : Colors.transparent,
      child: Center(child: Icon(icon, color: scheme.onSurfaceVariant)),
    );
    if (base == null) {
      return placeholder(Icons.photo_outlined);
    }

    final root = base.path.endsWith('/') ? base : base.replace(path: '${base.path}/');
    final url = root.resolve('media/v1/photos/${Uri.encodeComponent(id)}/${size.name}').toString();
    final store = ref.watch(photoStoreProvider);
    return Image(
      image: store == null ? NetworkImage(url) : StoredPhoto(url, name: '$id-${size.name}', store: store),
      fit: fit,
      frameBuilder: (_, child, frame, _) => frame == null ? meanwhile ?? placeholder(Icons.photo_outlined) : child,
      errorBuilder: (_, _, _) => meanwhile ?? placeholder(Icons.broken_image_outlined),
    );
  }
}

/// Stands where the photos of a listing would be when it has none.
class NoPhoto extends StatelessWidget {
  const NoPhoto({super.key});

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final muted = theme.colorScheme.onSurfaceVariant;
    return ColoredBox(
      color: theme.colorScheme.surfaceContainerHighest,
      child: Padding(
        padding: const EdgeInsets.all(Space.s),
        // The box has a fixed height: very large text shrinks instead of being cut.
        child: FittedBox(
          fit: BoxFit.scaleDown,
          child: Column(
            mainAxisSize: MainAxisSize.min,
            spacing: Space.s,
            children: [
              Icon(Icons.no_photography_outlined, size: 40, color: muted),
              Text(AppLocalizations.of(context).noPhoto, style: theme.textTheme.bodyMedium?.copyWith(color: muted)),
            ],
          ),
        ),
      ),
    );
  }
}
