import 'dart:async';
import 'dart:io';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart' show Rect;
import 'package:share_plus/share_plus.dart';

import '../../../core/api/api_client.dart';
import '../../../core/auth/auth_controller.dart';

/// How account deletion works on this server (the periods are configuration there).
class AccountDataState {
  const AccountDataState({
    required this.graceDays,
    required this.maxDays,
    this.deletionScheduledFor,
    this.deletionLatest,
  });

  /// Days between the request and the deletion.
  final int graceDays;

  /// The longest it can take after the request.
  final int maxDays;

  /// Set while a deletion is requested.
  final DateTime? deletionScheduledFor;

  /// When a requested deletion is finished at the latest.
  final DateTime? deletionLatest;
}

/// Data export and account deletion (Core.Api `/profile/v1/me`, ADR-0020).
class AccountDataRepository {
  AccountDataRepository(this._api);

  static const _me = '/profile/v1/me';

  /// 300 photos of the largest stored size stay well below this.
  static const maxExportBytes = 500 * 1024 * 1024;

  final ApiClient _api;

  Future<AccountDataState> load() async {
    final policy = await _api.getJson('/profile/v1/account-policy', authenticated: true);
    final profile = await _api.getJson(_me, authenticated: true);
    try {
      final deletion = profile['deletion'] as Map<String, Object?>?;
      final maxDays = policy['deletionMaxDays']! as int;
      return AccountDataState(
        graceDays: policy['deletionGraceDays']! as int,
        maxDays: maxDays,
        deletionLatest: deletion == null
            ? null
            : DateTime.parse(deletion['requestedAt']! as String).add(Duration(days: maxDays)),
        deletionScheduledFor: deletion == null ? null : DateTime.parse(deletion['scheduledFor']! as String),
      );
    } on Object {
      throw const ApiException(ApiFailure.server);
    }
  }

  Future<void> requestDeletion() => _api.postJson('$_me/deletion', null, authenticated: true);

  Future<void> cancelDeletion() => _api.delete('$_me/deletion', authenticated: true);

  /// Downloads the export into [files] and returns where it is.
  Future<String> export(ExportFiles files) => _api.download('$_me/export', files.save, maxBytes: maxExportBytes);
}

/// The downloaded export on this device. Behind an interface so widget tests touch neither files nor the share sheet.
abstract interface class ExportFiles {
  /// Writes the ZIP and returns its path. An incomplete one is deleted and reported as an error.
  Future<String> save(Stream<List<int>> content);

  Future<void> share(String path, {Rect? origin});

  /// Deletes every export left on this device, except one that is being written.
  Future<void> clear();
}

/// Exports live in the app's private temporary folder until the app starts again, the session ends, or "Your data" is
/// opened again: an app that received the file may still be reading it.
class DeviceExportFiles implements ExportFiles {
  DeviceExportFiles({Directory? temporary}) : _temporary = temporary ?? Directory.systemTemp;

  final Directory _temporary;
  bool _saving = false;

  Directory get _folder => Directory('${_temporary.path}/data-export');

  @override
  Future<String> save(Stream<List<int>> content) async {
    if (_saving) {
      throw StateError('An export is already being saved.');
    }

    await clear();
    _saving = true;
    final file = File('${_folder.path}/shweeain-data.zip');
    try {
      await _folder.create(recursive: true);
      final out = await file.open(mode: FileMode.writeOnly);
      try {
        await for (final chunk in content) {
          await out.writeFrom(chunk);
        }
      } finally {
        await out.close();
      }

      if (!await _complete(file)) {
        throw const ApiException(ApiFailure.offline);
      }

      _saving = false;
      return file.path;
    } on Object {
      _saving = false;
      await clear();
      rethrow;
    }
  }

  /// A ZIP ends with its 22-byte directory record; a download that broke off has none.
  static Future<bool> _complete(File file) async {
    final length = await file.length();
    if (length < 22) {
      return false;
    }

    final end = await file.openRead(length - 22, length - 18).expand((b) => b).toList();
    return end.length == 4 && end[0] == 0x50 && end[1] == 0x4b && end[2] == 0x05 && end[3] == 0x06;
  }

  @override
  Future<void> share(String path, {Rect? origin}) async {
    await SharePlus.instance.share(
      ShareParams(
        files: [XFile(path, mimeType: 'application/zip')],
        sharePositionOrigin: origin,
      ),
    );
  }

  @override
  Future<void> clear() async {
    if (_saving) {
      return;
    }

    // On Android share_plus hands other apps its own copy, in the app's cache folder next to ours.
    for (final folder in [_folder, Directory('${_temporary.parent.path}/cache/share_plus')]) {
      try {
        if (await folder.exists()) {
          await folder.delete(recursive: true);
        }
      } on FileSystemException {
        // Tried again the next time the page opens; the system also clears this folder.
      }
    }
  }
}

final exportFilesProvider = Provider<ExportFiles>((ref) => DeviceExportFiles());

/// Deletes exports when the app starts and when the session ends. Watched by the app itself.
final exportCleanupProvider = Provider<void>((ref) {
  if (!ref.watch(authControllerProvider.select((auth) => auth.signedIn))) {
    unawaited(ref.watch(exportFilesProvider).clear());
  }
});

final accountDataRepositoryProvider = Provider((ref) => AccountDataRepository(ref.watch(apiClientProvider)));

final accountDataProvider = FutureProvider.autoDispose<AccountDataState>((ref) {
  // Per account: read again when someone signs out or in.
  ref.watch(authControllerProvider.select((auth) => auth.signedIn));
  return ref.watch(accountDataRepositoryProvider).load();
}, retry: (_, _) => null);
