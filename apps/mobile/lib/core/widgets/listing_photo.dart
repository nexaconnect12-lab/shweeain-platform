import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../api/api_config.dart';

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
    return Image.network(
      root.resolve('media/v1/photos/${Uri.encodeComponent(id)}/${size.name}').toString(),
      fit: fit,
      frameBuilder: (_, child, frame, _) => frame == null ? meanwhile ?? placeholder(Icons.photo_outlined) : child,
      errorBuilder: (_, _, _) => meanwhile ?? placeholder(Icons.broken_image_outlined),
    );
  }
}
