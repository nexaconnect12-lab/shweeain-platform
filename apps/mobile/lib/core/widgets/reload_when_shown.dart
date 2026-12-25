import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_riverpod/misc.dart';
import 'package:material_ui/material_ui.dart';

import '../../l10n/generated/app_localizations.dart';
import '../api/api_client.dart';
import '../api/api_error_view.dart';

/// Keeps what [child] shows up to date: reloads [providers] when it opens on data loaded earlier, when it is shown
/// again (another tab or a page above it was in front), when the app comes back to the front, and with [every] also
/// on a timer while it is visible. It must be above the widget that watches the providers.
class ReloadWhenShown extends ConsumerStatefulWidget {
  const ReloadWhenShown({super.key, required this.providers, this.every, required this.child});

  final List<ProviderBase<Object?>> providers;
  final Duration? every;
  final Widget child;

  @override
  ConsumerState<ReloadWhenShown> createState() => _ReloadWhenShownState();
}

class _ReloadWhenShownState extends ConsumerState<ReloadWhenShown> {
  late final AppLifecycleListener _lifecycle;
  Timer? _timer;
  bool? _visible;

  @override
  void initState() {
    super.initState();
    _lifecycle = AppLifecycleListener(onResume: _reload);
    // The replacement named by the deprecation (`provider.exist`) is not in Riverpod 3.5.0.
    // ignore: deprecated_member_use
    if (widget.providers.any(ref.exists)) {
      _reloadAfterBuild();
    }

    if (widget.every case final every?) {
      _timer = Timer.periodic(every, (_) {
        final state = WidgetsBinding.instance.lifecycleState;
        if (state == null || state == AppLifecycleState.resumed) {
          _reload();
        }
      });
    }
  }

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    // Off in a tab that is not selected and under a full page; still on under a dialog.
    final visible = TickerMode.valuesOf(context).enabled;
    if (visible && _visible == false) {
      _reloadAfterBuild();
    }

    _visible = visible;
  }

  /// Providers must not change while widgets are being built.
  void _reloadAfterBuild() => WidgetsBinding.instance.addPostFrameCallback((_) => _reload());

  void _reload() {
    if (mounted && (_visible ?? false)) {
      widget.providers.forEach(ref.invalidate);
    }
  }

  @override
  void dispose() {
    _timer?.cancel();
    _lifecycle.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => widget.child;
}

extension KeepShownData<T> on AsyncValue<T> {
  /// The loaded data instead of an error that says nothing about the data (no connection, a busy server), so a reload
  /// nobody asked for never replaces a page. Other errors, such as "not found" or signed out, stay errors.
  AsyncValue<T> get keepingData => switch (this) {
    AsyncError(:final error, hasValue: true, :final value)
        when const {
          ApiFailure.offline,
          ApiFailure.timeout,
          ApiFailure.rateLimited,
          ApiFailure.server,
        }.contains(ApiErrorView.failureOf(error)) =>
      AsyncData(value as T),
    _ => this,
  };
}

/// For a reload the person asked for: says so when it fails, because the page keeps the older data.
Future<void> tellWhenReloadFails(BuildContext context, Future<void> reload) async {
  final messenger = ScaffoldMessenger.of(context);
  final l10n = AppLocalizations.of(context);
  try {
    await reload;
  } on Exception catch (e) {
    final offline = const {ApiFailure.offline, ApiFailure.timeout}.contains(ApiErrorView.failureOf(e));
    messenger.showSnackBar(SnackBar(content: Text(offline ? l10n.errorOfflineMessage : l10n.errorServerMessage)));
  }
}
