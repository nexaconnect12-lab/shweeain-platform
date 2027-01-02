import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api/api_client.dart';
import '../../../core/api/api_error_view.dart';
import '../../../core/design/tokens.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../data/search_filter.dart';
import '../data/search_repository.dart';
import 'search_widgets.dart';

/// A postal code to search near, and how far. The code is looked up as soon as it is complete.
class PostalPicker extends ConsumerStatefulWidget {
  const PostalPicker({
    super.key,
    required this.initial,
    required this.meters,
    required this.onChanged,
    required this.onLookingUp,
  });

  final SelectedPoint? initial;
  final int meters;
  final void Function(SelectedPoint? point, int meters) onChanged;
  final ValueChanged<bool> onLookingUp;

  /// Digits of a postal code in Singapore.
  static const length = 6;

  @override
  ConsumerState<PostalPicker> createState() => _PostalPickerState();
}

class _PostalPickerState extends ConsumerState<PostalPicker> with AutomaticKeepAliveClientMixin {
  late final _controller = TextEditingController(text: widget.initial?.code);
  late SelectedPoint? _point = widget.initial;
  late int _meters = widget.meters;
  bool _looking = false;
  bool _notFound = false;
  ApiFailure? _failure;

  /// Stays when another tab is opened, so that a lookup on its way still arrives.
  @override
  bool get wantKeepAlive => true;

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  void _typed(String text) {
    if (text == _point?.code) {
      return;
    }

    final had = _point != null;
    setState(() {
      _point = null;
      _notFound = false;
      _failure = null;
    });
    if (had) {
      widget.onChanged(null, _meters);
    }

    if (text.length == PostalPicker.length) {
      _lookUp();
    } else if (_looking) {
      _setLooking(false);
    }
  }

  void _setLooking(bool value) {
    setState(() => _looking = value);
    widget.onLookingUp(value);
  }

  Future<void> _lookUp() async {
    final code = _controller.text;
    // Another code may have been typed meanwhile; its own lookup answers then.
    bool stillWanted() => mounted && _controller.text == code;
    setState(() => _failure = null);
    _setLooking(true);
    try {
      final point = await ref.read(searchRepositoryProvider).findPostalCode(code);
      if (stillWanted()) {
        setState(() {
          _point = point;
          _notFound = point == null;
        });
        if (point != null) {
          widget.onChanged(point, _meters);
        }
      }
    } on Object catch (e) {
      if (stillWanted()) {
        setState(() => _failure = ApiErrorView.failureOf(e));
      }
    } finally {
      if (stillWanted()) {
        _setLooking(false);
      }
    }
  }

  String? _error(AppLocalizations l10n) => _notFound
      ? l10n.postalNotFound
      : switch (_failure) {
          null => null,
          ApiFailure.unavailable => l10n.postalSearchUnavailable,
          ApiFailure.offline => l10n.errorOfflineMessage,
          ApiFailure.timeout => l10n.errorTimeoutMessage,
          ApiFailure.rateLimited => l10n.errorRateLimitedMessage,
          ApiFailure.notConfigured => l10n.errorNotConfiguredMessage,
          _ => l10n.errorServerMessage,
        };

  @override
  Widget build(BuildContext context) {
    super.build(context);
    final l10n = AppLocalizations.of(context);
    final point = _point;
    return ListView(
      keyboardDismissBehavior: ScrollViewKeyboardDismissBehavior.onDrag,
      padding: const EdgeInsets.all(Space.l),
      children: [
        TextField(
          controller: _controller,
          keyboardType: TextInputType.number,
          inputFormatters: [
            FilteringTextInputFormatter.digitsOnly,
            LengthLimitingTextInputFormatter(PostalPicker.length),
          ],
          onChanged: _typed,
          decoration: InputDecoration(
            labelText: l10n.postalCodeLabel,
            helperText: l10n.postalSearchHint,
            helperMaxLines: 4,
            errorText: _error(l10n),
            errorMaxLines: 4,
            prefixIcon: const Icon(Icons.place_outlined),
            suffixIcon: _looking
                ? const Padding(
                    padding: EdgeInsets.all(Space.m),
                    child: SizedBox.square(dimension: 20, child: CircularProgressIndicator(strokeWidth: 2)),
                  )
                : _failure != null
                ? IconButton(onPressed: _lookUp, tooltip: l10n.tryAgain, icon: const Icon(Icons.refresh))
                : point != null
                ? Icon(Icons.check_circle, color: Theme.of(context).colorScheme.primary)
                : null,
          ),
        ),
        if (point != null) ...[
          const SizedBox(height: Space.xl),
          PostalDistanceChoices(
            code: point.code,
            selected: _meters,
            onSelected: (meters) {
              setState(() => _meters = meters);
              widget.onChanged(point, meters);
            },
          ),
        ],
      ],
    );
  }
}
