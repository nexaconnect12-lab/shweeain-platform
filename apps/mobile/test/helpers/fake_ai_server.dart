import 'dart:async';
import 'dart:convert';

import 'package:http/http.dart' as http;

/// AI help with synthetic answers (`/ai/v1`, ADR-0027); off unless a test turns it on.
class FakeAiServer {
  bool available = false;
  int remaining = 5;

  /// When set, the next request for a text answers with this status and code.
  (int, String)? fail;

  /// When set, answers wait for it.
  Completer<void>? hold;

  final List<Map<String, Object?>> asked = [];

  Future<(int, Map<String, Object?>)> handle(http.Request request, {required bool signedIn}) async {
    if (!signedIn) {
      return (401, {'status': 401, 'code': 'auth.invalid_token'});
    }

    if (request.method == 'GET') {
      return (200, {'available': available, 'remainingToday': remaining, 'requestsPerDay': 5});
    }

    final body = jsonDecode(request.body) as Map<String, Object?>;
    asked.add(body);
    await hold?.future;
    if (fail case (final status, final code)) {
      fail = null;
      return (status, {'status': status, 'code': code});
    }

    remaining--;
    final target = body['target'];
    return (
      200,
      {
        'titleMy': target == 'en' ? null : 'AI ခေါင်းစဉ်',
        'titleEn': target == 'my' ? null : 'AI title',
        'descriptionMy': target == 'en' ? null : 'AI ဖော်ပြချက်',
        'descriptionEn': target == 'my' ? null : 'AI description',
        'remainingToday': remaining,
      },
    );
  }
}
