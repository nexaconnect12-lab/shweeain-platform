import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/api/api_client.dart';
import 'post_models.dart';

/// What the member may ask of AI help today (`GET /ai/v1/status`, ADR-0027).
class AiHelpStatus {
  const AiHelpStatus({required this.available, required this.remainingToday});

  /// False without a provider key, when staff turned it off, or when this month's budget is used.
  final bool available;
  final int remainingToday;
}

enum AiHelpTask { write, toMyanmar, toEnglish, improve }

/// A text to look at first: nothing changes in the ad until the advertiser takes it over. A null part was not asked
/// for.
class AiProposal {
  const AiProposal({this.titleMy, this.titleEn, this.descriptionMy, this.descriptionEn});

  final String? titleMy;
  final String? titleEn;
  final String? descriptionMy;
  final String? descriptionEn;

  /// The ad with the proposed texts; parts without a proposal stay as they are.
  DraftData applyTo(DraftData data) {
    var next = data;
    for (final (path, value) in [
      ('text.titleMy', titleMy),
      ('text.titleEn', titleEn),
      ('text.descriptionMy', descriptionMy),
      ('text.descriptionEn', descriptionEn),
    ]) {
      if (value != null) {
        next = next.set(path, value);
      }
    }

    return next;
  }
}

abstract interface class AiHelpRepository {
  Future<AiHelpStatus> status();

  /// The API picks what the AI company may see: never the address, the contact channels or the unit number.
  Future<AiProposal> ask(AiHelpTask task, DraftData data);
}

class HttpAiHelpRepository implements AiHelpRepository {
  HttpAiHelpRepository(this._api);

  final ApiClient _api;

  /// Longer than the 90 seconds the API waits for the AI company, so its answer about what went wrong still arrives.
  static const patience = Duration(seconds: 100);

  @override
  Future<AiHelpStatus> status() async {
    final json = await _api.getJson('/ai/v1/status', authenticated: true);
    return switch (json) {
      {'available': final bool available, 'remainingToday': final int remaining} => AiHelpStatus(
        available: available,
        remainingToday: remaining,
      ),
      _ => throw const ApiException(ApiFailure.server),
    };
  }

  @override
  Future<AiProposal> ask(AiHelpTask task, DraftData data) async {
    // The unit number has no use there, so it does not leave the phone again.
    final answers = data.set('unitNumber', null).toJson();
    final json = await _api.postJson(
      '/ai/v1/listing-text',
      switch (task) {
        AiHelpTask.write => {'task': 'write', 'data': answers},
        AiHelpTask.improve => {'task': 'improve', 'data': answers},
        AiHelpTask.toMyanmar => {'task': 'translate', 'target': 'my', 'data': answers},
        AiHelpTask.toEnglish => {'task': 'translate', 'target': 'en', 'data': answers},
      },
      authenticated: true,
      timeout: patience,
    );
    String? text(String key) => json[key] is String ? json[key]! as String : null;
    final proposal = AiProposal(
      titleMy: text('titleMy'),
      titleEn: text('titleEn'),
      descriptionMy: text('descriptionMy'),
      descriptionEn: text('descriptionEn'),
    );
    if (proposal.applyTo(DraftData()) == DraftData()) {
      throw const ApiException(ApiFailure.server);
    }

    return proposal;
  }
}

final aiHelpRepositoryProvider = Provider<AiHelpRepository>(
  (ref) => HttpAiHelpRepository(ref.watch(apiClientProvider)),
);
