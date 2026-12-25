import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/api/api_client.dart';
import '../../../core/auth/auth_controller.dart';
import '../data/ai_help.dart';
import '../data/post_models.dart';

/// Whether AI help is offered; an error simply means it is not (the template always works).
final aiHelpStatusProvider = FutureProvider.autoDispose<AiHelpStatus>((ref) {
  ref.watch(authControllerProvider.select((s) => s.signedIn));
  return ref.watch(aiHelpRepositoryProvider).status();
}, retry: (_, _) => null);

sealed class AiHelpState {
  const AiHelpState();
}

class AiHelpIdle extends AiHelpState {
  const AiHelpIdle();
}

class AiHelpWorking extends AiHelpState {
  const AiHelpWorking();
}

class AiHelpProposed extends AiHelpState {
  const AiHelpProposed(this.proposal);

  final AiProposal proposal;
}

class AiHelpFailed extends AiHelpState {
  const AiHelpFailed(this.error);

  final Object error;
}

/// AI help for one ad. The wizard keeps it alive, so an answer that arrives while the advertiser looks at another
/// step is not lost: it has used one of today's requests.
class AiHelp extends Notifier<AiHelpState> {
  AiHelp(this.adId);

  final String adId;

  @override
  AiHelpState build() => const AiHelpIdle();

  Future<void> ask(AiHelpTask task, DraftData data) async {
    if (state is AiHelpWorking) {
      return;
    }

    state = const AiHelpWorking();
    AiHelpState next;
    try {
      next = AiHelpProposed(await ref.read(aiHelpRepositoryProvider).ask(task, data));
    } on ApiException catch (e) {
      next = AiHelpFailed(e);
    }

    if (ref.mounted) {
      state = next;
      ref.invalidate(aiHelpStatusProvider);
    }
  }

  void clear() => state = const AiHelpIdle();
}

final aiHelpProvider = NotifierProvider.autoDispose.family<AiHelp, AiHelpState, String>(AiHelp.new);
