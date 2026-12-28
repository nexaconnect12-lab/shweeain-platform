import 'package:flutter/gestures.dart';
import 'package:material_ui/material_ui.dart';

import '../../l10n/generated/app_localizations.dart';
import '../design/theme.dart';
import 'listing_photo.dart';

/// Shows the photos [ids] large, over the whole screen, starting with number [start]. Answers with the last one seen.
Future<int?> showPhotoViewer(BuildContext context, {required List<String> ids, required int start}) =>
    Navigator.of(context, rootNavigator: true).push<int>(
      MaterialPageRoute(
        fullscreenDialog: true,
        builder: (_) => PhotoViewer(ids: ids, start: start),
      ),
    );

/// Whole photos on black: swipe to the next, two fingers or a double tap to zoom. A zoomed photo is moved instead.
class PhotoViewer extends StatefulWidget {
  const PhotoViewer({super.key, required this.ids, required this.start});

  final List<String> ids;
  final int start;

  @override
  State<PhotoViewer> createState() => _PhotoViewerState();
}

class _PhotoViewerState extends State<PhotoViewer> {
  late final _pages = PageController(initialPage: widget.start);
  late int _page = widget.start;
  bool _zoomed = false;
  final _fingers = <int>{};

  @override
  void dispose() {
    _pages.dispose();
    super.dispose();
  }

  void _finger(int pointer, {required bool down}) {
    final several = _fingers.length > 1;
    down ? _fingers.add(pointer) : _fingers.remove(pointer);
    if (several != _fingers.length > 1) {
      setState(() {});
    }
  }

  void _close() => Navigator.of(context).pop(_page);

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final ids = widget.ids;
    return PopScope(
      canPop: false,
      onPopInvokedWithResult: (popped, _) => popped ? null : _close(),
      child: Theme(
        // Light on black in both themes: photos look best on black.
        data: AppTheme.forLocale(AppTheme.dark(), Localizations.localeOf(context)),
        child: Scaffold(
          backgroundColor: Colors.black,
          appBar: AppBar(
            backgroundColor: Colors.black,
            scrolledUnderElevation: 0,
            leading: CloseButton(onPressed: _close),
            title: ids.length > 1 ? ExcludeSemantics(child: Text('${_page + 1} / ${ids.length}')) : null,
          ),
          body: SafeArea(
            child: Listener(
              onPointerDown: (e) => _finger(e.pointer, down: true),
              onPointerUp: (e) => _finger(e.pointer, down: false),
              onPointerCancel: (e) => _finger(e.pointer, down: false),
              child: PageView.builder(
                controller: _pages,
                // Two fingers zoom, and one finger moves a zoomed photo: neither may turn the page.
                physics: _zoomed || _fingers.length > 1 ? const NeverScrollableScrollPhysics() : null,
                onPageChanged: (page) => setState(() {
                  _page = page;
                  _zoomed = false;
                }),
                itemCount: ids.length,
                itemBuilder: (context, i) => Semantics(
                  image: true,
                  label: ids.length > 1
                      ? '${l10n.photoNumber(i + 1)} (${i + 1} / ${ids.length})'
                      : l10n.photoNumber(i + 1),
                  child: _ZoomablePhoto(id: ids[i], onZoomed: (zoomed) => setState(() => _zoomed = zoomed)),
                ),
              ),
            ),
          ),
        ),
      ),
    );
  }
}

class _ZoomablePhoto extends StatefulWidget {
  const _ZoomablePhoto({required this.id, required this.onZoomed});

  final String id;
  final ValueChanged<bool> onZoomed;

  @override
  State<_ZoomablePhoto> createState() => _ZoomablePhotoState();
}

class _ZoomablePhotoState extends State<_ZoomablePhoto> {
  static const _doubleTapScale = 2.5;
  static const _maxScale = 4.0;

  double _scale = 1;

  /// Where the photo's top left corner is: zero or less in both directions, so no edge ever leaves the screen's edge.
  Offset _offset = Offset.zero;

  double _startScale = 1;
  Offset _held = Offset.zero; // the point of the photo under the fingers
  Offset _tapped = Offset.zero;

  bool get _zoomed => _scale > 1.01;

  /// Zooms to [scale] with the photo's point [held] under [finger], as far as the edges allow.
  void _show(double scale, Offset held, Offset finger) {
    final before = _zoomed;
    final size = context.size!;
    setState(() {
      _scale = scale.clamp(1, _maxScale);
      final at = finger - held * _scale;
      _offset = Offset(at.dx.clamp(size.width * (1 - _scale), 0), at.dy.clamp(size.height * (1 - _scale), 0));
    });
    if (_zoomed != before) {
      widget.onZoomed(_zoomed);
    }
  }

  Offset _pointAt(Offset finger) => (finger - _offset) / _scale;

  @override
  Widget build(BuildContext context) => RawGestureDetector(
    behavior: HitTestBehavior.opaque,
    excludeFromSemantics: true,
    gestures: {
      DoubleTapGestureRecognizer: GestureRecognizerFactoryWithHandlers<DoubleTapGestureRecognizer>(
        DoubleTapGestureRecognizer.new,
        (tap) => tap
          ..onDoubleTapDown = ((details) => _tapped = details.localPosition)
          ..onDoubleTap = () => _show(_zoomed ? 1 : _doubleTapScale, _pointAt(_tapped), _tapped),
      ),
      _ZoomGestureRecognizer: GestureRecognizerFactoryWithHandlers<_ZoomGestureRecognizer>(
        _ZoomGestureRecognizer.new,
        (zoom) => zoom
          ..oneFinger = _zoomed
          ..onStart = (details) {
            _startScale = _scale;
            _held = _pointAt(details.localFocalPoint);
          }
          ..onUpdate = (details) => _show(_startScale * details.scale, _held, details.localFocalPoint),
      ),
    },
    child: ClipRect(
      child: Transform(
        transform: Matrix4.identity()
          ..translateByDouble(_offset.dx, _offset.dy, 0, 1)
          ..scaleByDouble(_scale, _scale, 1, 1),
        child: SizedBox.expand(
          child: ListingPhoto(
            id: widget.id,
            size: PhotoSize.large,
            fit: BoxFit.contain,
            // The size already on the page, so there is no black screen while the large one is on its way.
            meanwhile: SizedBox.expand(
              child: ListingPhoto(id: widget.id, size: PhotoSize.medium, fit: BoxFit.contain),
            ),
          ),
        ),
      ),
    ),
  );
}

/// Takes one finger only while the photo is zoomed. Otherwise a quick swipe, which passes the limits of both gestures in
/// one step, would be taken for a zoom and the page would not turn.
class _ZoomGestureRecognizer extends ScaleGestureRecognizer {
  bool oneFinger = false;

  @override
  void resolve(GestureDisposition disposition) {
    if (disposition == GestureDisposition.accepted && pointerCount < 2 && !oneFinger) {
      return;
    }
    super.resolve(disposition);
  }
}
