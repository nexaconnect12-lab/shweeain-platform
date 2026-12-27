import 'package:material_ui/material_ui.dart';

import '../design/tokens.dart';

/// What an empty page is about.
enum EmptyScene {
  /// Rooms, and everything without a scene of its own.
  house,

  /// Messages.
  chat,

  /// Notes: requests, saved searches, notifications.
  notes,
}

/// A small drawing of our own for empty pages, in the colours of the theme, with [icon] in its corner. Decoration
/// only: the title below says the same in words.
class EmptyPicture extends StatelessWidget {
  const EmptyPicture({super.key, required this.icon, this.scene = EmptyScene.house});

  final IconData icon;
  final EmptyScene scene;

  static const _size = Size(176, 128);

  @override
  Widget build(BuildContext context) {
    final colours = Theme.of(context).colorScheme;
    return ExcludeSemantics(
      child: SizedBox.fromSize(
        size: _size,
        child: Stack(
          children: [
            Positioned.fill(child: CustomPaint(painter: _ScenePainter(scene, colours, context.appColors.brandGold))),
            PositionedDirectional(
              end: 14,
              bottom: 4,
              child: DecoratedBox(
                decoration: BoxDecoration(
                  color: colours.primary,
                  shape: BoxShape.circle,
                  border: Border.all(color: colours.surface, width: 3),
                ),
                child: Padding(
                  padding: const EdgeInsets.all(Space.s),
                  child: Icon(icon, size: Sizes.iconM, color: colours.onPrimary),
                ),
              ),
            ),
          ],
        ),
      ),
    );
  }
}

/// Drawn on a field of 176 x 128.
class _ScenePainter extends CustomPainter {
  const _ScenePainter(this.scene, this.colours, this.gold);

  final EmptyScene scene;
  final ColorScheme colours;
  final Color gold;

  @override
  void paint(Canvas canvas, Size size) {
    final back = Paint()..color = colours.secondaryContainer;
    canvas
      ..drawCircle(const Offset(88, 62), 58, back)
      ..drawCircle(const Offset(24, 38), 7, back)
      ..drawCircle(const Offset(158, 24), 5, back);
    switch (scene) {
      case EmptyScene.house:
        _house(canvas);
      case EmptyScene.chat:
        _chat(canvas);
      case EmptyScene.notes:
        _notes(canvas);
    }
  }

  Paint _fill(Color colour) => Paint()..color = colour;

  Paint _line(Color colour, double width) => Paint()
    ..color = colour
    ..style = PaintingStyle.stroke
    ..strokeWidth = width
    ..strokeCap = StrokeCap.round
    ..strokeJoin = StrokeJoin.round;

  RRect _box(double left, double top, double width, double height, double radius) =>
      RRect.fromRectAndRadius(Rect.fromLTWH(left, top, width, height), Radius.circular(radius));

  void _house(Canvas canvas) {
    final paper = _fill(colours.surfaceContainerLowest);
    final teal = _fill(colours.primary);
    canvas
      // Ground, and a tree beside the house.
      ..drawLine(const Offset(22, 106), const Offset(154, 106), _line(colours.outline, 3))
      ..drawLine(const Offset(38, 104), const Offset(38, 80), _line(colours.outline, 3))
      ..drawOval(const Rect.fromLTWH(26, 52, 24, 34), teal)
      // Walls, roof, windows with the light on, door.
      ..drawRect(const Rect.fromLTWH(62, 58, 56, 47), paper)
      ..drawPath(
        Path()
          ..moveTo(54, 60)
          ..lineTo(90, 30)
          ..lineTo(126, 60),
        _line(colours.primary, 7),
      )
      ..drawRRect(_box(69, 67, 14, 14, 2), _fill(gold))
      ..drawRRect(_box(97, 67, 14, 14, 2), _fill(gold))
      ..drawRRect(_box(84, 84, 13, 21, 2), teal);
  }

  void _chat(Canvas canvas) {
    final teal = _fill(colours.primary);
    canvas
      ..drawRRect(_box(38, 28, 72, 40, 12), _fill(colours.surfaceContainerLowest))
      ..drawPath(
        Path()
          ..moveTo(50, 62)
          ..lineTo(50, 80)
          ..lineTo(68, 66)
          ..close(),
        _fill(colours.surfaceContainerLowest),
      )
      ..drawLine(const Offset(52, 42), const Offset(94, 42), _line(colours.outline, 4))
      ..drawLine(const Offset(52, 54), const Offset(78, 54), _line(colours.outline, 4))
      ..drawRRect(_box(72, 74, 62, 32, 12), teal);
    for (final x in const [90.0, 102.0, 114.0]) {
      canvas.drawCircle(Offset(x, 90), 3.5, _fill(gold));
    }
  }

  void _notes(Canvas canvas) {
    final paper = _fill(colours.surfaceContainerLowest);
    canvas
      ..save()
      ..translate(88, 64)
      ..rotate(-0.14)
      ..drawRRect(_box(-36, -38, 62, 78, 6), _fill(colours.primary))
      ..restore()
      ..drawRRect(_box(60, 24, 62, 80, 6), paper)
      ..drawCircle(const Offset(91, 24), 6, _fill(gold));
    for (final (y, end) in const [(48.0, 110.0), (62.0, 110.0), (76.0, 96.0)]) {
      canvas
        ..drawCircle(Offset(72, y), 3, _fill(gold))
        ..drawLine(Offset(82, y), Offset(end, y), _line(colours.outline, 3));
    }
  }

  @override
  bool shouldRepaint(_ScenePainter old) => old.scene != scene || old.colours != colours || old.gold != gold;
}
