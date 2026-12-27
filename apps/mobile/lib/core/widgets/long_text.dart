import 'package:material_ui/material_ui.dart';

import '../../l10n/generated/app_localizations.dart';

/// A text of any length: a long one shows its first lines and "Read more".
class LongText extends StatefulWidget {
  const LongText(this.text, {super.key, this.lines = 6});

  final String text;
  final int lines;

  @override
  State<LongText> createState() => _LongTextState();
}

class _LongTextState extends State<LongText> {
  bool _open = false;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final style = DefaultTextStyle.of(context).style.merge(Theme.of(context).textTheme.bodyMedium);
    return LayoutBuilder(
      builder: (context, constraints) {
        final painter = TextPainter(
          text: TextSpan(text: widget.text, style: style),
          maxLines: widget.lines,
          textDirection: Directionality.of(context),
          textScaler: MediaQuery.textScalerOf(context),
          locale: Localizations.localeOf(context),
        )..layout(maxWidth: constraints.maxWidth);
        final long = painter.didExceedMaxLines;
        painter.dispose();
        return Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              widget.text,
              style: style,
              maxLines: long && !_open ? widget.lines : null,
              overflow: long && !_open ? TextOverflow.ellipsis : null,
            ),
            if (long)
              TextButton(
                onPressed: () => setState(() => _open = !_open),
                child: Text(_open ? l10n.showLess : l10n.readMore),
              ),
          ],
        );
      },
    );
  }
}
