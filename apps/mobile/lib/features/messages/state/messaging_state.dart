import 'dart:async';

import 'package:flutter/widgets.dart' show AppLifecycleListener, AppLifecycleState, WidgetsBinding;
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/api/api_config.dart';
import '../../../core/auth/auth_controller.dart';
import '../../search/state/search_state.dart';
import '../data/messaging_live.dart';
import '../data/messaging_models.dart';
import '../data/messaging_repository.dart';

/// Without a live connection, open conversation screens refresh this often (build setting, ADR-0017).
const messagingPollInterval = Duration(
  seconds: int.fromEnvironment('SHWEEAIN_MESSAGING_POLL_SECONDS', defaultValue: 20),
);

/// Whether the person can see the app. In the background nothing is fetched and nothing counts as read: pushes tell
/// about new messages there.
bool appIsVisible() => switch (WidgetsBinding.instance.lifecycleState) {
  AppLifecycleState.hidden || AppLifecycleState.paused || AppLifecycleState.detached => false,
  _ => true,
};

final liveSocketFactoryProvider = Provider<LiveSocketFactory>((ref) => const IoLiveSocketFactory());

/// The live connection to the messaging hub while a messaging screen is open and someone is signed in. Its value says
/// whether it is connected; screens refresh on a timer while it is not, and once when it comes back (to catch up on
/// what arrived meanwhile). It reconnects after a pause when it drops. In the background it is closed.
///
/// Every build (sign-in, sign-out, account switch) starts a new generation; work begun for an older generation is
/// dropped when it finishes, so a connection opened with the previous person's token never survives.
class LiveConnection extends Notifier<bool> {
  LiveSession? _session;
  StreamSubscription<LiveEvent>? _subscription;
  Timer? _retry;
  int _attempt = 0;
  int _generation = 0;

  static const _backoff = [Duration(seconds: 5), Duration(seconds: 15), Duration(seconds: 30), Duration(seconds: 60)];

  @override
  bool build() {
    final signedIn = ref.watch(authControllerProvider.select((auth) => auth.signedIn));
    final base = ref.watch(apiConfigProvider).apiBaseUrl;
    final generation = ++_generation;
    _attempt = 0;
    ref.onDispose(() {
      _generation++;
      _stop();
    });
    if (signedIn && base != null) {
      final lifecycle = AppLifecycleListener(
        onHide: () {
          _generation++;
          _stop();
          state = false;
        },
        onShow: () {
          _attempt = 0;
          unawaited(_connect(base, ++_generation));
        },
      );
      ref.onDispose(lifecycle.dispose);
      if (appIsVisible()) {
        unawaited(_connect(base, generation));
      }
    }

    return false;
  }

  Future<void> _connect(Uri base, int generation) async {
    _stop();
    try {
      final token = await ref.read(authControllerProvider.notifier).accessToken();
      if (token == null || generation != _generation) {
        return;
      }

      final session = await LiveSession.connect(ref.read(liveSocketFactoryProvider), base, token);
      if (generation != _generation) {
        await session.close();
        return;
      }

      _stop();
      _session = session;
      _attempt = 0;
      state = true;
      _subscription = session.events.listen(
        _deliver,
        onDone: () => _dropped(base, generation),
        onError: (Object _) => _dropped(base, generation),
      );
    } on Object {
      _dropped(base, generation);
    }
  }

  void _dropped(Uri base, int generation) {
    if (generation != _generation) {
      return;
    }

    state = false;
    _subscription = null;
    _session = null;
    final delay = _backoff[_attempt.clamp(0, _backoff.length - 1)];
    _attempt++;
    _retry?.cancel();
    _retry = Timer(delay, () {
      if (generation == _generation) {
        unawaited(_connect(base, generation));
      }
    });
  }

  void _deliver(LiveEvent event) {
    switch (event) {
      case LiveMessage(:final message):
        if (ref.read(threadProvider(message.conversationId).exists)) {
          ref.read(threadProvider(message.conversationId).notifier).receive(message);
        }
      case LiveChanged(:final message):
        if (ref.read(threadProvider(message.conversationId).exists)) {
          ref.read(threadProvider(message.conversationId).notifier).changed(message);
        }
      case LiveRead(:final conversationId, :final seq):
        if (ref.read(threadProvider(conversationId).exists)) {
          ref.read(threadProvider(conversationId).notifier).otherRead(seq);
        }
      case LiveReaction(:final conversationId, :final messageId, :final mine, :final other):
        if (ref.read(threadProvider(conversationId).exists)) {
          ref.read(threadProvider(conversationId).notifier).reacted(messageId, mine: mine, other: other);
        }
        return; // changes nothing in the list or the counts
      case LiveHidden(:final conversationId, :final messageId):
        if (ref.read(threadProvider(conversationId).exists)) {
          ref.read(threadProvider(conversationId).notifier).removed(messageId);
        }
    }

    if (ref.read(conversationsProvider.exists)) {
      ref.read(conversationsProvider.notifier).receive(event);
    }

    ref.invalidate(messagingUnreadProvider);
  }

  void _stop() {
    _retry?.cancel();
    _retry = null;
    unawaited(_subscription?.cancel());
    _subscription = null;
    final session = _session;
    _session = null;
    if (session != null) {
      unawaited(session.close().catchError((Object _) {}));
    }
  }
}

final liveConnectionProvider = NotifierProvider.autoDispose<LiveConnection, bool>(LiveConnection.new);

/// The number on the Messages tab; 0 when signed out.
final messagingUnreadProvider = FutureProvider<int>((ref) async {
  final signedIn = ref.watch(authControllerProvider.select((auth) => auth.signedIn));
  return signedIn ? ref.watch(messagingRepositoryProvider).unreadCount() : 0;
}, retry: noRetry);

/// The person's conversations: the pinned ones, then the others, each newest message first.
class ConversationsNotifier extends AsyncNotifier<ConversationPage> {
  bool _loadingMore = false;

  MessagingRepository get _repository => ref.read(messagingRepositoryProvider);

  @override
  Future<ConversationPage> build() {
    // Per account: rebuilt when someone signs out or in, so one person's data is never shown to the next.
    ref.watch(authControllerProvider.select((auth) => auth.signedIn));
    return ref.watch(messagingRepositoryProvider).conversations();
  }

  /// Reloads the first page quietly (keeps showing the old list meanwhile).
  Future<void> refresh() async {
    try {
      final page = await _repository.conversations();
      if (ref.mounted) {
        state = AsyncData(page);
      }
    } on Exception {
      // Kept as it was; the next refresh may work.
    }
  }

  Future<void> loadMore() async {
    final current = state.value;
    if (current?.nextCursor == null || _loadingMore) {
      return;
    }

    _loadingMore = true;
    try {
      final next = await _repository.conversations(cursor: current!.nextCursor);
      final latest = state.value;
      if (ref.mounted && latest != null) {
        final seen = {for (final c in latest.items) c.id};
        state = AsyncData(
          ConversationPage(
            items: [...latest.items, ...next.items.where((c) => seen.add(c.id))],
            nextCursor: next.nextCursor,
          ),
        );
      }
    } finally {
      _loadingMore = false;
    }
  }

  Future<void> hide(String id) async {
    await _repository.hide(id);
    final latest = state.value;
    if (ref.mounted && latest != null) {
      state = AsyncData(
        ConversationPage(items: [...latest.items.where((c) => c.id != id)], nextCursor: latest.nextCursor),
      );
      ref.invalidate(messagingUnreadProvider);
    }
  }

  /// Keeps a conversation at the top, or no longer; throws on failure.
  Future<void> pin(Conversation conversation, {required bool pinned}) async {
    await _repository.pin(conversation.id, pinned: pinned);
    if (ref.mounted) {
      final known = state.value?.items.where((c) => c.id == conversation.id).firstOrNull;
      upsert((known ?? conversation).copyWith(pinned: pinned));
      if (!pinned) {
        await refresh(); // it may belong further down than what is loaded
      }
    }
  }

  /// Applies a change made in an open conversation or pushed live.
  void upsert(Conversation conversation) {
    final current = state.value;
    if (current == null) {
      return;
    }

    final others = current.items.where((c) => c.id != conversation.id);
    final known = current.items.where((c) => c.id == conversation.id).firstOrNull;
    final merged = conversation.canSend == null && known != null
        ? conversation.copyWith(canSend: known.canSend)
        : conversation;
    state = AsyncData(ConversationPage(items: [merged, ...others]..sort(_order), nextCursor: current.nextCursor));
  }

  void receive(LiveEvent event) {
    final current = state.value;
    if (current == null) {
      return;
    }

    switch (event) {
      case LiveMessage(:final message):
        final known = current.items.where((c) => c.id == message.conversationId).firstOrNull;
        if (known == null) {
          unawaited(refresh());
          return;
        }

        if (message.seq <= known.lastSeq) {
          return; // already shown (a refresh got it first, or a repeat)
        }

        upsert(
          known.copyWith(
            lastSeq: message.seq,
            lastMessage: message.body,
            lastMessageMine: message.mine,
            lastMessageDeleted: message.deleted,
            lastMessageAt: message.sentAt,
            unread: message.mine ? 0 : known.unread + 1,
          ),
        );
      case LiveRead(:final conversationId, :final seq):
        final known = current.items.where((c) => c.id == conversationId).firstOrNull;
        if (known != null) {
          upsert(known.copyWith(otherReadSeq: seq));
        }
      case LiveHidden() || LiveChanged():
        unawaited(refresh()); // the preview may be another message now
      case LiveReaction():
        break;
    }
  }

  static int _order(Conversation a, Conversation b) =>
      a.pinned == b.pinned ? b.lastMessageAt.compareTo(a.lastMessageAt) : (a.pinned ? -1 : 1);
}

final conversationsProvider = AsyncNotifierProvider.autoDispose<ConversationsNotifier, ConversationPage>(
  ConversationsNotifier.new,
  retry: noRetry,
);

/// The conversation the person already has about an ad, looked up when they want to write about it.
final startedConversationProvider = FutureProvider.autoDispose.family<String?, ({SubjectKind kind, String subjectId})>((
  ref,
  about,
) {
  ref.watch(authControllerProvider.select((auth) => auth.signedIn));
  return ref.watch(messagingRepositoryProvider).findStarted(kind: about.kind, subjectId: about.subjectId);
}, retry: noRetry);

/// The person's messages with a star, latest star first.
class StarredNotifier extends AsyncNotifier<StarredPage> {
  bool _loadingMore = false;

  @override
  Future<StarredPage> build() {
    ref.watch(authControllerProvider.select((auth) => auth.signedIn));
    return ref.watch(messagingRepositoryProvider).starred();
  }

  Future<void> loadMore() async {
    final cursor = state.value?.nextCursor;
    if (cursor == null || _loadingMore) {
      return;
    }

    _loadingMore = true;
    try {
      final next = await ref.read(messagingRepositoryProvider).starred(cursor: cursor);
      final latest = state.value;
      if (ref.mounted && latest != null) {
        final seen = {for (final s in latest.items) s.message.id};
        state = AsyncData(
          StarredPage(
            items: [...latest.items, ...next.items.where((s) => seen.add(s.message.id))],
            nextCursor: next.nextCursor,
          ),
        );
      }
    } finally {
      _loadingMore = false;
    }
  }

  /// Takes the star away; throws on failure.
  Future<void> remove(ChatMessage message) async {
    await ref.read(messagingRepositoryProvider).star(message.conversationId, message.id, starred: false);
    final latest = state.value;
    if (ref.mounted && latest != null) {
      state = AsyncData(
        StarredPage(items: [...latest.items.where((s) => s.message.id != message.id)], nextCursor: latest.nextCursor),
      );
    }
  }
}

final starredProvider = AsyncNotifierProvider.autoDispose<StarredNotifier, StarredPage>(
  StarredNotifier.new,
  retry: noRetry,
);

/// One conversation: messages newest first, older ones loaded on request.
class ThreadState {
  const ThreadState({required this.conversation, required this.messages, this.nextBeforeSeq});

  final Conversation conversation;

  /// Newest first.
  final List<ChatMessage> messages;
  final int? nextBeforeSeq;

  ThreadState copyWith({
    Conversation? conversation,
    List<ChatMessage>? messages,
    int? nextBeforeSeq,
    bool clearCursor = false,
  }) => ThreadState(
    conversation: conversation ?? this.conversation,
    messages: messages ?? this.messages,
    nextBeforeSeq: clearCursor ? null : (nextBeforeSeq ?? this.nextBeforeSeq),
  );
}

class ThreadNotifier extends AsyncNotifier<ThreadState> {
  ThreadNotifier(this.conversationId);

  final String conversationId;
  bool _loadingOlder = false;

  /// Messages the person deleted while the page is open: an answer that was on its way must not bring them back.
  final Set<String> _removed = {};

  MessagingRepository get _repository => ref.read(messagingRepositoryProvider);

  @override
  Future<ThreadState> build() async {
    ref.watch(authControllerProvider.select((auth) => auth.signedIn));
    final page = await ref.watch(messagingRepositoryProvider).messages(conversationId);
    return ThreadState(conversation: page.conversation, messages: page.items, nextBeforeSeq: page.nextBeforeSeq);
  }

  /// Fetches the newest page and merges it (polling while there is no live connection).
  Future<void> refresh() async {
    final current = state.value;
    if (current == null) {
      return;
    }

    try {
      final page = await _repository.messages(conversationId);
      final latest = state.value;
      if (ref.mounted && latest != null) {
        state = AsyncData(
          latest.copyWith(
            conversation: _newer(latest.conversation, page.conversation),
            messages: _merge(latest.messages, page.items),
          ),
        );
      }
    } on Exception {
      // Kept as it was; the next refresh may work.
    }
  }

  Future<void> loadOlder() async {
    final current = state.value;
    if (current?.nextBeforeSeq == null || _loadingOlder) {
      return;
    }

    _loadingOlder = true;
    try {
      final page = await _repository.messages(conversationId, beforeSeq: current!.nextBeforeSeq);
      final latest = state.value;
      if (ref.mounted && latest != null) {
        state = AsyncData(
          latest.copyWith(
            messages: _merge(latest.messages, page.items),
            nextBeforeSeq: page.nextBeforeSeq,
            clearCursor: page.nextBeforeSeq == null,
          ),
        );
      }
    } finally {
      _loadingOlder = false;
    }
  }

  /// Loads older messages until the one at [seq] is there; false when it is not in the conversation any more.
  Future<bool> loadBackTo(int seq) async {
    while (true) {
      final current = state.value;
      if (current == null || current.messages.any((m) => m.seq == seq)) {
        return current != null;
      }

      final next = current.nextBeforeSeq;
      if (next == null || next <= seq) {
        return false;
      }

      await loadOlder();
      if (!ref.mounted || state.value?.nextBeforeSeq == next) {
        return false; // nothing came
      }
    }
  }

  /// Sends a message; throws on failure (the composer keeps the text).
  Future<void> send(String body, {ChatMessage? replyTo}) async {
    final sent = await _repository.send(conversationId, body, replyToId: replyTo?.id);
    final latest = state.value;
    if (ref.mounted && latest != null) {
      final conversation = _newer(latest.conversation, sent.conversation.copyWith(canSend: true));
      state = AsyncData(latest.copyWith(conversation: conversation, messages: _merge(latest.messages, [sent.message])));
      _changed(conversation);
    }
  }

  /// Sets or (null) removes the person's reaction, shown at once and put back when it fails; throws on failure.
  Future<void> react(ChatMessage message, MessageReaction? reaction) async {
    reacted(message.id, mine: reaction, other: message.otherReaction);
    try {
      await _repository.react(conversationId, message.id, reaction);
    } on Exception {
      if (ref.mounted) {
        final other = state.value?.messages.where((m) => m.id == message.id).firstOrNull?.otherReaction;
        reacted(message.id, mine: message.myReaction, other: other);
      }

      rethrow;
    }
  }

  /// Marks a message with the person's star or takes it away, shown at once and put back when it fails; throws on failure.
  Future<void> star(ChatMessage message, {required bool starred}) async {
    _showStar(message.id, starred: starred);
    try {
      await _repository.star(conversationId, message.id, starred: starred);
    } on Exception {
      if (ref.mounted) {
        _showStar(message.id, starred: message.starred);
      }

      rethrow;
    }
  }

  void _showStar(String messageId, {required bool starred}) {
    final current = state.value;
    if (current != null) {
      state = AsyncData(
        current.copyWith(
          messages: [for (final m in current.messages) m.id == messageId ? m.withStar(starred: starred) : m],
        ),
      );
    }
  }

  /// Keeps this conversation at the top of the person's list, or no longer; throws on failure.
  Future<void> pin({required bool pinned}) async {
    await _repository.pin(conversationId, pinned: pinned);
    final latest = state.value;
    if (ref.mounted && latest != null) {
      final conversation = latest.conversation.copyWith(pinned: pinned);
      state = AsyncData(latest.copyWith(conversation: conversation));
      _changed(conversation);
      _previewChanged();
    }
  }

  void reacted(String messageId, {required MessageReaction? mine, required MessageReaction? other}) {
    final current = state.value;
    if (current != null) {
      state = AsyncData(
        current.copyWith(
          messages: [
            for (final m in current.messages) m.id == messageId ? m.withReactions(mine: mine, other: other) : m,
          ],
        ),
      );
    }
  }

  /// Changes the text of the person's own message; throws on failure (the composer keeps the text).
  Future<void> edit(ChatMessage message, String body) async {
    final edited = await _repository.edit(conversationId, message.id, body);
    if (ref.mounted) {
      changed(edited);
      _previewChanged();
    }
  }

  /// Deletes the person's own message for both people; throws on failure.
  Future<void> deleteMessage(ChatMessage message) async {
    await _repository.deleteMessage(conversationId, message.id);
    if (ref.mounted) {
      changed(message.asDeleted());
      _previewChanged();
    }
  }

  /// Shows a message as it is now, also where it is quoted.
  void changed(ChatMessage message) {
    final current = state.value;
    if (current == null) {
      return;
    }

    final quote = QuotedMessage(
      id: message.id,
      mine: message.mine,
      body: message.deleted ? null : message.body,
      deleted: message.deleted,
    );
    state = AsyncData(
      current.copyWith(
        messages: [
          for (final m in current.messages)
            if (m.id == message.id) message else if (m.replyTo?.id == message.id) m.withQuote(quote) else m,
        ],
      ),
    );
  }

  /// Deletes a message for this person only; throws on failure.
  Future<void> hideMessage(ChatMessage message) async {
    await _repository.hideMessage(conversationId, message.id);
    if (ref.mounted) {
      removed(message.id);
      _previewChanged();
    }
  }

  void _previewChanged() {
    if (ref.read(conversationsProvider.exists)) {
      unawaited(ref.read(conversationsProvider.notifier).refresh());
    }
  }

  void removed(String messageId) {
    _removed.add(messageId);
    final current = state.value;
    if (current != null) {
      state = AsyncData(current.copyWith(messages: _merge(current.messages, const [])));
    }
  }

  bool _marking = false;

  /// Marks everything shown as read, when there is something unread. One at a time; messages that arrive meanwhile
  /// stay unread and are marked by the next call.
  Future<void> markRead() async {
    final current = state.value;
    if (_marking || current == null || current.conversation.unread == 0 || current.messages.isEmpty) {
      return;
    }

    _marking = true;
    final newest = current.messages.first.seq;
    try {
      await _repository.markRead(conversationId, newest);
    } on Exception {
      return;
    } finally {
      _marking = false;
    }

    final latest = state.value;
    if (ref.mounted && latest != null) {
      final unread = (latest.conversation.lastSeq - newest).clamp(0, latest.conversation.unread);
      final read = latest.conversation.copyWith(unread: unread);
      state = AsyncData(latest.copyWith(conversation: read));
      _changed(read);
      ref.invalidate(messagingUnreadProvider);
      if (unread > 0) {
        unawaited(markRead());
      }
    }
  }

  void receive(ChatMessage message) {
    final current = state.value;
    if (current == null || current.messages.any((m) => m.seq == message.seq)) {
      return;
    }

    final conversation = current.conversation.copyWith(
      lastSeq: message.seq > current.conversation.lastSeq ? message.seq : current.conversation.lastSeq,
      lastMessage: message.body,
      lastMessageMine: message.mine,
      lastMessageDeleted: message.deleted,
      lastMessageAt: message.sentAt,
      unread: message.mine ? 0 : current.conversation.unread + 1,
    );
    state = AsyncData(current.copyWith(conversation: conversation, messages: _merge(current.messages, [message])));
  }

  void otherRead(int seq) {
    final current = state.value;
    if (current != null && seq > current.conversation.otherReadSeq) {
      state = AsyncData(current.copyWith(conversation: current.conversation.copyWith(otherReadSeq: seq)));
    }
  }

  Future<void> block() async {
    await _repository.block(conversationId);
    await refresh();
  }

  Future<void> report(ReportReason reason, {required bool block}) async {
    await _repository.report(conversationId, reason: reason, block: block);
    if (block) {
      await refresh();
    }
  }

  void _changed(Conversation conversation) {
    if (ref.read(conversationsProvider.exists)) {
      ref.read(conversationsProvider.notifier).upsert(conversation);
    }
  }

  /// The server's view of the conversation, unless it is older than what live events already showed.
  static Conversation _newer(Conversation shown, Conversation fetched) => fetched.lastSeq >= shown.lastSeq
      ? fetched.copyWith(
          otherReadSeq: fetched.otherReadSeq > shown.otherReadSeq ? fetched.otherReadSeq : shown.otherReadSeq,
        )
      : shown;

  List<ChatMessage> _merge(List<ChatMessage> a, List<ChatMessage> b) {
    final bySeq = {for (final m in a) m.seq: m, for (final m in b) m.seq: m};
    return bySeq.values.where((m) => !_removed.contains(m.id)).toList()..sort((x, y) => y.seq.compareTo(x.seq));
  }
}

final threadProvider = AsyncNotifierProvider.autoDispose.family<ThreadNotifier, ThreadState, String>(
  ThreadNotifier.new,
  retry: noRetry,
);
