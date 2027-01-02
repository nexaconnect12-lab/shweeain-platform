import 'dart:async';
import 'dart:typed_data';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_riverpod/misc.dart' show KeepAliveLink;
import 'package:image_picker/image_picker.dart';

import '../../../core/api/api_client.dart';
import '../../../core/auth/auth_controller.dart';
import '../../search/data/search_repository.dart' show searchCountry;
import '../data/post_models.dart';
import '../data/post_repository.dart';

/// The signed-in user's drafts, newest first; empty when signed out.
final draftListProvider = FutureProvider.autoDispose<List<DraftSummary>>((ref) async {
  final signedIn = ref.watch(authControllerProvider.select((s) => s.signedIn));
  return signedIn ? ref.watch(postRepositoryProvider).drafts() : const [];
});

enum SaveStatus {
  /// Everything the user entered is on the server.
  saved,

  /// Changes wait for the autosave delay.
  pending,
  saving,

  /// The last save failed (offline, for example); the next change or [DraftEditor.flush] tries again.
  failed,

  /// The draft was changed elsewhere (another device); the user reloads the server's copy.
  conflict,
}

/// Photos on their way to the server, and those that did not arrive. Kept with the draft's state, so that changing
/// the step of the wizard loses neither.
class PhotoUploads {
  const PhotoUploads({this.done = 0, this.total = 0, this.failed = const []});

  final int done;
  final int total;

  /// Can be tried again. Photos the server refused are not among them.
  final List<PickedPhoto> failed;

  bool get running => done < total;
}

class DraftEditorState {
  const DraftEditorState({
    required this.id,
    required this.version,
    required this.data,
    this.status = SaveStatus.saved,
    this.address,
    this.uploads = const PhotoUploads(),
  });

  final String id;

  /// The version the server holds; sent with every save.
  final int version;
  final DraftData data;
  final SaveStatus status;

  /// The address found for the postal code (not part of the draft; looked up again when the wizard opens).
  final PostalAddress? address;

  final PhotoUploads uploads;

  DraftEditorState copyWith({
    int? version,
    DraftData? data,
    SaveStatus? status,
    PostalAddress? address,
    bool clearAddress = false,
    PhotoUploads? uploads,
  }) => DraftEditorState(
    id: id,
    version: version ?? this.version,
    data: data ?? this.data,
    status: status ?? this.status,
    address: clearAddress ? null : address ?? this.address,
    uploads: uploads ?? this.uploads,
  );
}

/// How long typing must pause before the draft is saved (FR-LST-02).
final autosaveDelayProvider = Provider<Duration>((_) => const Duration(milliseconds: 800));

/// One draft being edited: answers change locally at once and are saved after a pause, one save at a time, always
/// with the version the server last returned. A version conflict is shown, never overwritten. Subclasses edit other
/// documents of the same shape (a published listing, Phase 14) by replacing [loadDocument], [saveDocument] and
/// [autosave].
class DraftEditor extends AsyncNotifier<DraftEditorState> {
  DraftEditor(this.draftId);

  final String draftId;

  Timer? _timer;
  Future<void>? _inFlight;

  /// Held while changes wait to be saved: leaving the wizard must not throw away what was just typed (K-194).
  KeepAliveLink? _unsaved;

  /// Why the last save failed; null after a successful one.
  Object? _saveError;

  PostRepository get _repository => ref.read(postRepositoryProvider);

  /// Whether changes are saved by themselves after [autosaveDelayProvider]; otherwise only [flush] saves.
  bool get autosave => true;

  /// Error codes meaning the server holds a newer version.
  static const conflictCodes = {'listing.draft_version_conflict', 'listing.concurrent_change'};

  Future<Draft> loadDocument() => _repository.load(draftId);

  Future<Draft> saveDocument(DraftEditorState sent) => _repository.save(sent.id, sent.version, sent.data);

  @override
  Future<DraftEditorState> build() async {
    ref.onDispose(() {
      _timer?.cancel();
      _unsaved = null;
    });
    final draft = await loadDocument();
    final postal = draft.data.text('postalCode');
    PostalAddress? address;
    if (postal != null) {
      try {
        address = await _repository.lookUpPostalCode(postal);
      } on ApiException {
        address = null;
      }
    }

    return DraftEditorState(id: draft.id, version: draft.version, data: draft.data, address: address);
  }

  DraftEditorState? get _current => state.value;

  /// Changes the answers and schedules a save.
  void edit(DraftData Function(DraftData data) change) {
    final current = _current;
    if (current == null || current.status == SaveStatus.conflict) {
      return;
    }

    final data = change(current.data);
    if (data == current.data) {
      return;
    }

    state = AsyncData(current.copyWith(data: data, status: SaveStatus.pending));
    _timer?.cancel();
    if (autosave) {
      _unsaved ??= ref.keepAlive();
      _timer = Timer(ref.read(autosaveDelayProvider), () => unawaited(flush()));
    }
  }

  void set(String path, Object? value) => edit((data) => data.set(path, value));

  /// For leaving the wizard: saves what is unsaved right after the page change (nothing may change during it).
  void saveOnLeaving() {
    if (_unsaved != null) {
      _timer?.cancel();
      _timer = Timer(Duration.zero, () => unawaited(flush()));
    }
  }

  /// Saves now if anything is unsaved, and waits for it. Returns whether everything is saved.
  Future<bool> flush() async {
    _timer?.cancel();
    while (_inFlight != null) {
      await _inFlight;
    }

    final current = _current;
    if (current == null || current.status == SaveStatus.conflict) {
      return false;
    }

    if (current.status == SaveStatus.saved) {
      return true;
    }

    final saving = _save(current);
    _inFlight = saving;
    try {
      await saving;
    } finally {
      _inFlight = null;
    }

    final status = _current?.status;
    if (status != SaveStatus.pending) {
      _unsaved?.close();
      _unsaved = null;
    }

    return status == SaveStatus.saved;
  }

  Future<void> _save(DraftEditorState sent) async {
    state = AsyncData(sent.copyWith(status: SaveStatus.saving));
    try {
      final saved = await saveDocument(sent);
      _saveError = null;
      if (!ref.mounted) {
        return;
      }

      // Answers typed while saving stay, and are saved next.
      final now = _current!;
      final changedMeanwhile = now.data != sent.data;
      state = AsyncData(
        now.copyWith(version: saved.version, status: changedMeanwhile ? SaveStatus.pending : SaveStatus.saved),
      );
      if (changedMeanwhile && autosave) {
        _timer?.cancel();
        _timer = Timer(ref.read(autosaveDelayProvider), () => unawaited(flush()));
      }

      if (autosave) {
        // The list shows the title, cover photo and date.
        ref.invalidate(draftListProvider);
      }
    } on ApiException catch (e) {
      _saveError = e;
      if (!ref.mounted) {
        return;
      }

      final conflict = conflictCodes.contains(e.code);
      state = AsyncData(_current!.copyWith(status: conflict ? SaveStatus.conflict : SaveStatus.failed));
    } on Exception catch (e) {
      _saveError = e;
      // Anything else (no connection, a malformed answer) must not leave the indicator on "saving".
      if (ref.mounted) {
        state = AsyncData(_current!.copyWith(status: SaveStatus.failed));
      }
    }
  }

  /// After a conflict: drops the local changes and loads the server's copy.
  Future<void> reload() async {
    _timer?.cancel();
    state = const AsyncLoading();
    state = await AsyncValue.guard(build);
  }

  /// Looks up the postal code, keeps it in the draft and the address for display. Null when not found.
  Future<PostalAddress?> lookUp(String postalCode) async {
    final code = postalCode.trim();
    final address = await _repository.lookUpPostalCode(code);
    final current = _current;
    if (current != null && ref.mounted) {
      state = AsyncData(address == null ? current.copyWith(clearAddress: true) : current.copyWith(address: address));
      edit((data) => data.set('countryCode', searchCountry).set('postalCode', code));
    }

    return address;
  }

  static const _uploadsAtOnce = 2;
  Future<void>? _uploading;

  /// Uploads photos two at a time and adds each in the order they were picked; the first photo is the cover. Those
  /// that did not arrive wait in [PhotoUploads.failed]. Returns how many were refused or had no room: trying those
  /// again would not help.
  Future<int> addPhotos(List<PickedPhoto> photos, {required int limit}) async {
    final start = _current;
    if (start == null || start.uploads.running || photos.isEmpty) {
      return 0;
    }

    final room = (limit - start.data.photoIds.length).clamp(0, photos.length);
    final waiting = photos.sublist(0, room);
    final failed = [...start.uploads.failed];
    final ids = List<String?>.filled(room, null);
    var refused = photos.length - room;
    var next = 0;
    var done = 0;

    void show() {
      if (ref.mounted && _current != null) {
        state = AsyncData(
          _current!.copyWith(
            uploads: PhotoUploads(done: done, total: room, failed: List.unmodifiable(failed)),
          ),
        );
      }
    }

    Future<void> work() async {
      while (next < room && ref.mounted) {
        final i = next++;
        try {
          final uploaded = await _repository.upload(waiting[i].bytes, waiting[i].contentType);
          if (!ref.mounted) {
            return;
          }

          ids[i] = uploaded.id;
          ref.read(photoCacheProvider.notifier).remember(uploaded.id, waiting[i].bytes);
          edit((data) => data.set('photoIds', _inserted(data.photoIds, ids, i)));
        } on ApiException catch (e) {
          e.failure == ApiFailure.invalid ? refused++ : failed.add(waiting[i]);
        }

        done++;
        show();
      }
    }

    // Leaving the wizard meanwhile must not lose photos on their way.
    final alive = ref.keepAlive();
    show();
    final all = Future.wait([for (var i = 0; i < _uploadsAtOnce; i++) work()]);
    _uploading = all;
    try {
      await all;
    } finally {
      _uploading = null;
      alive.close();
    }

    return refused;
  }

  /// Photo [i] of a batch in its place among those of the batch that are already there; the person may have moved or
  /// removed some meanwhile.
  static List<String> _inserted(List<String> present, List<String?> batch, int i) {
    final before = batch.sublist(0, i).reversed.where(present.contains).firstOrNull;
    final after = batch.sublist(i + 1).where(present.contains).firstOrNull;
    final at = before != null
        ? present.indexOf(before) + 1
        : after != null
        ? present.indexOf(after)
        : present.length;
    return [...present]..insert(at, batch[i]!);
  }

  Future<int> retryPhotos({required int limit}) {
    final failed = _current?.uploads.failed ?? const [];
    leaveOutFailedPhotos();
    return addPhotos(failed, limit: limit);
  }

  void leaveOutFailedPhotos() {
    final current = _current;
    if (current != null && !current.uploads.running) {
      state = AsyncData(current.copyWith(uploads: const PhotoUploads()));
    }
  }

  /// Done when no photo is on its way any more.
  Future<void> photosArrived() async {
    while (_uploading != null) {
      await _uploading;
    }
  }

  void movePhoto(int from, int to) => edit((data) {
    final ids = data.photoIds;
    final id = ids.removeAt(from);
    ids.insert(to.clamp(0, ids.length), id);
    return data.set('photoIds', ids);
  });

  /// Takes the photo out of the draft, then deletes the file (best effort: unused photos are cleaned up anyway).
  Future<void> removePhoto(String id) async {
    edit((data) => data.set('photoIds', data.photoIds..remove(id)));
    if (await flush()) {
      try {
        await _repository.deletePhoto(id);
      } on ApiException {
        // Still in use elsewhere, or offline: the server removes unused photos later.
      }
    }
  }

  /// The server checks its own copy, so an answer it refused to save is reported instead: the check would otherwise
  /// call everything after that answer missing.
  Future<DraftCheck> check() async {
    // The last page asks while it is being built, when nothing may change yet.
    await Future<void>.value();
    if (!await flush()) {
      final error = _saveError;
      if (error is ApiException && error.failure == ApiFailure.invalid) {
        return DraftCheck.refused(error.fields);
      }

      throw error ?? const ApiException(ApiFailure.conflict, code: 'listing.draft_not_saved');
    }

    return _repository.check(draftId);
  }

  Future<PublishResult> publish() async {
    await photosArrived();
    if (!await flush()) {
      throw const ApiException(ApiFailure.conflict, code: 'listing.draft_not_saved');
    }

    final result = await _repository.publish(draftId, _current!.version);
    ref.invalidate(draftListProvider);
    return result;
  }
}

final draftEditorProvider = AsyncNotifierProvider.autoDispose.family<DraftEditor, DraftEditorState, String>(
  DraftEditor.new,
);

/// A photo chosen on the phone, already reduced in size by the picker.
class PickedPhoto {
  const PickedPhoto(this.bytes, this.contentType);

  final Uint8List bytes;
  final String contentType;
}

/// Chooses photos from the gallery. Replaced in tests.
abstract interface class PhotoPicker {
  Future<List<PickedPhoto>> pick({required int max});
}

class DevicePhotoPicker implements PhotoPicker {
  final ImagePicker _picker = ImagePicker();

  /// Large photos are scaled down and re-compressed on the phone first (FR-LST-04); the server re-encodes them again
  /// and removes every metadata block (location included).
  @override
  Future<List<PickedPhoto>> pick({required int max}) async {
    if (max <= 0) {
      return const [];
    }

    // pickMultiImage needs a limit of at least 2, so one remaining place uses the single-photo picker.
    final files = max == 1
        ? [?await _picker.pickImage(source: ImageSource.gallery, maxWidth: 2048, maxHeight: 2048, imageQuality: 85)]
        : await _picker.pickMultiImage(maxWidth: 2048, maxHeight: 2048, imageQuality: 85, limit: max);
    return [for (final file in files.take(max)) PickedPhoto(await file.readAsBytes(), _type(file))];
  }

  static String _type(XFile file) {
    final name = file.name.toLowerCase();
    return file.mimeType ??
        (name.endsWith('.png')
            ? 'image/png'
            : name.endsWith('.webp')
            ? 'image/webp'
            : 'image/jpeg');
  }
}

final photoPickerProvider = Provider<PhotoPicker>((_) => DevicePhotoPicker());

/// Bytes of photos uploaded in this session, so thumbnails show without downloading them again.
class PhotoCache extends Notifier<Map<String, Uint8List>> {
  @override
  Map<String, Uint8List> build() {
    ref.watch(authControllerProvider.select((s) => s.signedIn));
    return const {};
  }

  void remember(String id, Uint8List bytes) => state = {...state, id: bytes};
}

final photoCacheProvider = NotifierProvider<PhotoCache, Map<String, Uint8List>>(PhotoCache.new);

/// A photo's small version: from this session's uploads, otherwise from the API (with the access token).
final photoThumbnailProvider = FutureProvider.autoDispose.family<Uint8List, String>((ref, id) async {
  final cached = ref.read(photoCacheProvider)[id];
  return cached ?? ref.watch(postRepositoryProvider).thumbnail(id);
});

/// The most photos one listing may have (`GET /listings/v1/limits`; staff can change it). Asked each time the wizard
/// opens. Until it is known, or when it cannot be loaded, the usual 12 is shown; the server decides when publishing.
final maxPhotosProvider = FutureProvider.autoDispose<int>((ref) async {
  final json = await ref.watch(apiClientProvider).getJson('/listings/v1/limits');
  return json['maxPhotos'] is int ? json['maxPhotos']! as int : defaultMaxPhotos;
}, retry: (_, _) => null);

const defaultMaxPhotos = 12;
