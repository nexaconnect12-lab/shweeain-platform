import 'dart:convert';

import 'package:http/http.dart' as http;

/// An in-memory version of the appeals endpoints (Core.Api `/appeals/v1`, ADR-0025): one appeal for each removal, by
/// the signed-in owner. Synthetic data only.
class FakeAppealsServer {
  /// States by ad ID; an ad that is not here was not removed (404).
  final Map<String, Map<String, Object?>> states = {};

  /// Explanations received, as (path, text).
  final List<(String, String)> sent = [];

  /// When set, the next appeal is refused with this status and problem `code`.
  (int, String)? refuseNext;

  void removed(String id, {String reason = 'scam', bool canAppeal = true, String? status, bool known = true}) =>
      states[id] = {
        'reason': known ? reason : null,
        'removedAt': known ? '2026-12-20T02:00:00Z' : null,
        'appealUntil': known ? '2027-01-19T02:00:00Z' : null,
        'canAppeal': known && canAppeal,
        'status': status,
        'appealedAt': status == null ? null : '2026-12-21T02:00:00Z',
        'decidedAt': null,
      };

  (int, Map<String, Object?>) handle(http.Request request, {required bool signedIn}) {
    final match = RegExp(r'^/appeals/v1/(?:listings|wanted)/([0-9a-f-]{36})$').firstMatch(request.url.path);
    if (!signedIn) {
      return (401, {'status': 401});
    }

    final state = states[match?.group(1)];
    if (state == null) {
      return (404, {'status': 404, 'code': 'appeal.subject_not_found'});
    }

    if (request.method == 'GET') {
      return (200, state);
    }

    final refusal = refuseNext;
    if (refusal != null) {
      refuseNext = null;
      return (refusal.$1, {'status': refusal.$1, 'code': refusal.$2});
    }

    if (!(state['canAppeal']! as bool)) {
      return (409, {'status': 409, 'code': 'appeal.already_made'});
    }

    sent.add((request.url.path, (jsonDecode(request.body) as Map<String, Object?>)['explanation']! as String));
    state.addAll({'canAppeal': false, 'status': 'open', 'appealedAt': '2026-12-21T02:00:00Z'});
    return (201, state);
  }
}
