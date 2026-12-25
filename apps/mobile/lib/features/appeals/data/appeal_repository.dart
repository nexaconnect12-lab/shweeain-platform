import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/api/api_client.dart';

/// The removed ad an appeal is about (Core.Api `/appeals/v1`, ADR-0025).
enum AppealSubject {
  listing('listings'),
  wantedRequest('wanted');

  const AppealSubject(this.path);

  /// The path segment of the endpoint.
  final String path;
}

/// Why the user's ad was removed and what can still be done about it.
class AppealState {
  const AppealState({
    this.reason,
    this.removedAt,
    this.appealUntil,
    required this.canAppeal,
    this.status,
    this.appealedAt,
  });

  factory AppealState.fromJson(Map<String, Object?> json) {
    DateTime? time(String key) => json[key] is String ? DateTime.parse(json[key]! as String) : null;
    return AppealState(
      reason: json['reason'] as String?,
      removedAt: time('removedAt'),
      appealUntil: time('appealUntil'),
      canAppeal: json['canAppeal']! as bool,
      status: json['status'] as String?,
      appealedAt: time('appealedAt'),
    );
  }

  /// The moderation reason code.
  final String? reason;

  /// Null when the server has no record of the decision; then it cannot be appealed.
  final DateTime? removedAt;
  final DateTime? appealUntil;
  final bool canAppeal;

  /// `open`, `accepted`, `declined` or `closed`; null without an appeal.
  final String? status;
  final DateTime? appealedAt;
}

/// Asks that somebody else looks again at a removed ad. Signed-in users, about their own ads.
abstract interface class AppealRepository {
  /// The most characters the explanation may have; the server refuses longer ones.
  static const maxExplanationLength = 1000;

  Future<AppealState> load(AppealSubject subject, String id);

  Future<AppealState> appeal(AppealSubject subject, String id, String explanation);
}

class HttpAppealRepository implements AppealRepository {
  HttpAppealRepository(this._api);

  final ApiClient _api;

  @override
  Future<AppealState> load(AppealSubject subject, String id) async =>
      _parse(await _api.getJson(_path(subject, id), authenticated: true));

  @override
  Future<AppealState> appeal(AppealSubject subject, String id, String explanation) async =>
      _parse(await _api.postJson(_path(subject, id), {'explanation': explanation.trim()}, authenticated: true));

  static final _uuid = RegExp(r'^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$');

  static String _path(AppealSubject subject, String id) =>
      _uuid.hasMatch(id) ? '/appeals/v1/${subject.path}/$id' : throw const ApiException(ApiFailure.invalid);

  static AppealState _parse(Map<String, Object?> json) {
    try {
      return AppealState.fromJson(json);
    } on FormatException {
      throw const ApiException(ApiFailure.server);
    } on TypeError {
      throw const ApiException(ApiFailure.server);
    }
  }
}

final appealRepositoryProvider = Provider<AppealRepository>(
  (ref) => HttpAppealRepository(ref.watch(apiClientProvider)),
);

/// The state for one removed ad; null when the server says there is nothing to appeal.
final appealProvider = FutureProvider.autoDispose.family<AppealState?, (AppealSubject, String)>((ref, key) async {
  try {
    return await ref.watch(appealRepositoryProvider).load(key.$1, key.$2);
  } on ApiException catch (e) {
    if (e.failure == ApiFailure.notFound) {
      return null;
    }

    rethrow;
  }
});
