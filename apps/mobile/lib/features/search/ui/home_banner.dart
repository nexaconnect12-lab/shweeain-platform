import 'package:material_ui/material_ui.dart';

import '../../../core/design/tokens.dart';

/// The top of the home page: a drawing of our own, homes along an MRT line at dusk, with [child] (the search bar) on
/// its lower edge. The sky starts in the colour of the app bar above it. Decoration only, so it says nothing to a
/// screen reader, and it holds no text, so the text size does not matter.
class HomeBanner extends StatelessWidget {
  const HomeBanner({super.key, required this.child});

  final Widget child;

  static const height = 132.0;

  /// How far [child] reaches into the picture.
  static const _overlap = 28.0;

  /// The colour the sky starts with, for the app bar.
  static Color sky(ColorScheme colours) => colours.primaryContainer;

  @override
  Widget build(BuildContext context) {
    final colours = Theme.of(context).colorScheme;
    return Stack(
      children: [
        PositionedDirectional(
          top: 0,
          start: 0,
          end: 0,
          height: height,
          child: ExcludeSemantics(
            child: ClipRRect(
              borderRadius: const BorderRadius.vertical(bottom: Radius.circular(Radii.l)),
              child: CustomPaint(painter: _TownPainter(colours, context.appColors.brandGold)),
            ),
          ),
        ),
        Padding(padding: const EdgeInsets.fromLTRB(Space.l, height - _overlap, Space.l, Space.s), child: child),
      ],
    );
  }
}

/// Everything stands on the ground line and repeats to the right, so the scene fills a phone and a tablet alike.
class _TownPainter extends CustomPainter {
  const _TownPainter(this.colours, this.gold);

  final ColorScheme colours;
  final Color gold;

  static const _ground = 100.0;

  /// Width of one stretch of the town.
  static const _stretch = 360.0;

  @override
  void paint(Canvas canvas, Size size) {
    final area = Offset.zero & size;
    canvas.drawRect(
      area,
      Paint()
        ..shader = LinearGradient(
          begin: Alignment.topCenter,
          end: Alignment.bottomCenter,
          colors: [HomeBanner.sky(colours), colours.tertiaryContainer],
        ).createShader(area),
    );
    canvas.drawCircle(Offset(size.width * 0.62, 40), 15, Paint()..color = gold);

    for (var x = 0.0; x < size.width; x += _stretch) {
      canvas
        ..save()
        ..translate(x, 0);
      _farHomes(canvas);
      _nearHomes(canvas);
      canvas.restore();
    }
    _track(canvas, size);
    _train(canvas, size.width * 0.30);
  }

  Paint _fill(Color colour) => Paint()..color = colour;

  void _farHomes(Canvas canvas) {
    final far = _fill(Color.lerp(HomeBanner.sky(colours), colours.primary, 0.28)!);
    for (final (left, width, height) in const [
      (0.0, 34.0, 58.0),
      (38.0, 26.0, 76.0),
      (104.0, 40.0, 50.0),
      (150.0, 24.0, 68.0),
      (196.0, 44.0, 44.0),
      (262.0, 28.0, 72.0),
      (330.0, 30.0, 60.0),
    ]) {
      canvas.drawRect(Rect.fromLTRB(left, _ground - height, left + width, _ground), far);
    }
  }

  void _nearHomes(Canvas canvas) {
    _block(canvas, left: 14, columns: 5, floors: 5);
    _tree(canvas, 86);
    _block(canvas, left: 168, columns: 4, floors: 3);
    _tree(canvas, 156);
    _tree(canvas, 232);
    _block(canvas, left: 278, columns: 5, floors: 6);
    _tree(canvas, 268);
  }

  /// A block of flats with a corridor line under each floor and some lights on.
  void _block(Canvas canvas, {required double left, required int columns, required int floors}) {
    const floor = 11.0;
    const column = 11.0;
    final width = columns * column + 5;
    final top = _ground - floors * floor - 8;
    final line = _fill(colours.outlineVariant);
    final dark = _fill(colours.primary);
    canvas
      ..drawRect(Rect.fromLTRB(left, top, left + width, _ground), _fill(colours.surfaceContainerLowest))
      ..drawRect(Rect.fromLTRB(left - 2, top - 4, left + width + 2, top), dark);
    for (var f = 0; f < floors; f++) {
      final y = top + 3 + f * floor;
      canvas.drawRect(Rect.fromLTWH(left, y + 7.5, width, 1), line);
      for (var c = 0; c < columns; c++) {
        final lit = (f * 3 + c * 2) % 5 < 2;
        canvas.drawRect(Rect.fromLTWH(left + 5 + c * column, y, 6, 6), lit ? _fill(gold) : dark);
      }
    }
  }

  void _tree(Canvas canvas, double x) {
    canvas
      ..drawRect(Rect.fromLTWH(x - 1, _ground - 14, 2, 14), _fill(colours.outline))
      ..drawOval(
        Rect.fromCenter(center: Offset(x, _ground - 20), width: 16, height: 20),
        _fill(Color.lerp(colours.primary, gold, 0.25)!),
      );
  }

  /// The raised track in front of the homes.
  void _track(Canvas canvas, Size size) {
    final concrete = _fill(colours.outlineVariant);
    canvas
      ..drawRect(Rect.fromLTRB(0, _ground, size.width, size.height), _fill(colours.secondaryContainer))
      ..drawRect(Rect.fromLTWH(0, _ground - 4, size.width, 5), concrete);
    for (var x = 30.0; x < size.width; x += 72) {
      canvas.drawRect(Rect.fromLTRB(x, _ground, x + 7, size.height), concrete);
    }
  }

  void _train(Canvas canvas, double left) {
    const top = _ground - 20;
    const car = 48.0;
    for (var i = 0; i < 3; i++) {
      final x = left + i * (car + 2);
      canvas
        ..drawRRect(
          RRect.fromRectAndRadius(Rect.fromLTWH(x, top, car, 16), const Radius.circular(4)),
          _fill(colours.inverseSurface),
        )
        ..drawRect(Rect.fromLTWH(x, top + 11, car, 2), _fill(gold));
      for (var w = 0; w < 4; w++) {
        canvas.drawRRect(
          RRect.fromRectAndRadius(Rect.fromLTWH(x + 5 + w * 10, top + 4, 7, 5), const Radius.circular(1)),
          _fill(colours.secondaryContainer),
        );
      }
    }
  }

  @override
  bool shouldRepaint(_TownPainter old) => old.colours != colours || old.gold != gold;
}
