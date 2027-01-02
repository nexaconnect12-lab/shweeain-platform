import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/api/api_client.dart';

/// What is reported: a listing or a Room Wanted request (Core.Api `/reports/v1`, Phase 20).
enum ReportSubject {
  listing('listings'),
  wantedRequest('wanted');

  const ReportSubject(this.path);

  /// The path segment of the endpoint.
  final String path;
}

/// Why an ad is reported, with its wire code.
enum AdReportReason {
  scam('scam'),
  danger('danger'),
  wrongInformation('wrong_information'),
  alreadyRented('already_rented'),
  offensive('offensive'),
  discriminatory('discriminatory'),
  other('other');

  const AdReportReason(this.wire);

  final String wire;
}

/// Reports about ads to the moderation team (Phase 20). Signed-in users only.
abstract interface class ReportRepository {
  /// The most characters the details may have; the server refuses longer ones (`report.details_too_long`).
  static const maxDetailsLength = 500;

  /// Sends the report. Succeeds (202) also when the person already reported this ad.
  Future<void> report(ReportSubject subject, String subjectId, {required AdReportReason reason, String? details});
}

class HttpReportRepository implements ReportRepository {
  HttpReportRepository(this._api);

  final ApiClient _api;

  static const _base = '/reports/v1';

  @override
  Future<void> report(
    ReportSubject subject,
    String subjectId, {
    required AdReportReason reason,
    String? details,
  }) async {
    final text = details?.trim();
    await _api.postJson('$_base/${subject.path}/${_id(subjectId)}', {
      'reason': reason.wire,
      if (text != null && text.isNotEmpty) 'details': text,
    }, authenticated: true);
  }

  static final _uuid = RegExp(r'^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$');

  static String _id(String id) => _uuid.hasMatch(id) ? id : throw const ApiException(ApiFailure.invalid);
}

final reportRepositoryProvider = Provider<ReportRepository>(
  (ref) => HttpReportRepository(ref.watch(apiClientProvider)),
);
