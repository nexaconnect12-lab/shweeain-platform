import 'dart:convert';

import 'package:http/http.dart' as http;

/// An in-memory version of the reports endpoints (Core.Api `/reports/v1`, Phase 20): signed-in only, 202 for a new
/// report and again for a repeated one, and scripted refusals. Synthetic data only.
class FakeReportsServer {
  /// Reports received, as (path, decoded body).
  final List<(String, Map<String, Object?>)> sent = [];

  /// When set, the next report is refused with this status and problem `code` (null code: none in the problem).
  (int, String?)? refuseNext;

  (int, Map<String, Object?>?) handle(http.Request request, {required bool signedIn}) {
    final path = request.url.path;
    if (request.method != 'POST' || !RegExp(r'^/reports/v1/(listings|wanted)/[0-9a-f-]{36}$').hasMatch(path)) {
      return (404, {'status': 404});
    }

    if (!signedIn) {
      return (401, {'status': 401});
    }

    final refusal = refuseNext;
    if (refusal != null) {
      refuseNext = null;
      return (refusal.$1, {'status': refusal.$1, 'code': ?refusal.$2});
    }

    sent.add((path, jsonDecode(request.body) as Map<String, Object?>));
    return (202, null);
  }
}
