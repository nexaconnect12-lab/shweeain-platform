import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/api/api_client.dart';
import '../../../core/auth/auth_controller.dart';
import '../../messages/data/messaging_models.dart';

/// Someone the signed-in user blocked. The app has no names, so a conversation the two had says who it is.
class BlockedPerson {
  const BlockedPerson({required this.blockId, required this.blockedAt, this.conversation});

  final String blockId;
  final DateTime blockedAt;

  /// Null when no conversation is left, or when the server does not send it yet.
  final BlockedConversation? conversation;

  /// Null when the entry cannot be read.
  static BlockedPerson? fromJson(Object? json) {
    if (json is! Map) {
      return null;
    }

    final id = json['blockId'];
    final at = DateTime.tryParse('${json['createdAt']}');
    return id is! String || at == null
        ? null
        : BlockedPerson(blockId: id, blockedAt: at, conversation: BlockedConversation.fromJson(json['conversation']));
  }
}

class BlockedConversation {
  const BlockedConversation({
    required this.id,
    required this.subjectKind,
    required this.isStarter,
    this.titleEn,
    this.titleMy,
  });

  final String id;
  final SubjectKind subjectKind;

  /// True when the signed-in user wrote first; false when it is about their own ad or request.
  final bool isStarter;
  final String? titleEn;
  final String? titleMy;

  String? title(String language) => language == 'my' ? (titleMy ?? titleEn) : (titleEn ?? titleMy);

  static BlockedConversation? fromJson(Object? json) {
    if (json is! Map) {
      return null;
    }

    final kind = SubjectKind.parse(json['subjectKind']);
    final id = json['id'];
    return kind == null || id is! String
        ? null
        : BlockedConversation(
            id: id,
            subjectKind: kind,
            isStarter: json['role'] == 'starter',
            titleEn: json['titleEn'] as String?,
            titleMy: json['titleMy'] as String?,
          );
  }
}

/// The signed-in user's blocks (Core.Api `/profile/v1/me/blocks`). Blocking itself happens in a conversation.
class BlocksRepository {
  BlocksRepository(this._api);

  static const _blocks = '/profile/v1/me/blocks';

  final ApiClient _api;

  /// Newest first.
  Future<List<BlockedPerson>> load() async {
    final json = await _api.getJson(_blocks, authenticated: true);
    try {
      return [for (final item in json['items']! as List) ?BlockedPerson.fromJson(item)];
    } on Object {
      throw const ApiException(ApiFailure.server);
    }
  }

  /// A block that is already gone (undone on another device) counts as undone.
  Future<void> unblock(String blockId) async {
    try {
      await _api.delete('$_blocks/${Uri.encodeComponent(blockId)}', authenticated: true);
    } on ApiException catch (e) {
      if (e.code != 'profile.block_not_found') {
        rethrow;
      }
    }
  }
}

final blocksRepositoryProvider = Provider((ref) => BlocksRepository(ref.watch(apiClientProvider)));

final blocksProvider = FutureProvider.autoDispose<List<BlockedPerson>>((ref) {
  // Per account: read again when someone signs out or in.
  ref.watch(authControllerProvider.select((auth) => auth.signedIn));
  return ref.watch(blocksRepositoryProvider).load();
}, retry: (_, _) => null);
