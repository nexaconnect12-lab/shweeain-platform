import 'dart:async';
import 'dart:io';
import 'dart:typed_data';
import 'dart:ui' as ui;

import 'package:flutter/foundation.dart';
import 'package:flutter/painting.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

/// Public photos of ads, kept in the app's temporary folder so that opening the app again does not download them
/// again. A photo never changes under its ID. Only the app reads the folder; the system may empty it at any time, and
/// every failure here only means a download.
class PhotoStore {
  PhotoStore(this._folder, {this.keep = const Duration(days: 3), this.maxBytes = 60 * 1024 * 1024, this._now});

  factory PhotoStore.ofDevice() => PhotoStore(Directory('${Directory.systemTemp.path}/ad-photos'));

  final Directory _folder;

  /// Short: a photo that was taken down should not stay on phones.
  final Duration keep;

  /// After a clean-up at most this much stays, the newest first.
  final int maxBytes;

  final DateTime Function()? _now;
  DateTime get _time => (_now ?? DateTime.now)();

  /// Once per start, before the first photo is read.
  late final Future<void> _ready = _cleanUp();

  File _file(String name) => File('${_folder.path}/$name');

  /// Names come from IDs of our server; anything else is never used as a file name.
  static final _safe = RegExp(r'^[0-9a-zA-Z-]{1,80}$');

  /// The kept photo; null when there is none, or only an old one.
  Future<Uint8List?> read(String name) async {
    if (!_safe.hasMatch(name)) {
      return null;
    }

    try {
      await _ready;
      final file = _file(name);
      final stat = await file.stat();
      if (stat.type != FileSystemEntityType.file || _time.difference(stat.modified) > keep) {
        return null;
      }

      return await file.readAsBytes();
    } on FileSystemException {
      return null;
    }
  }

  Future<void> write(String name, Uint8List bytes) async {
    if (!_safe.hasMatch(name)) {
      return;
    }

    try {
      await _ready;
      await _folder.create(recursive: true);
      // First under another name: a half-written file is never taken for a photo.
      final part = _file('$name.${identityHashCode(bytes)}.part');
      await part.writeAsBytes(bytes);
      await part.rename(_file(name).path);
    } on FileSystemException {
      // No room or no folder: shown from memory, downloaded again next time.
    }
  }

  /// For a file that turned out not to be a picture.
  Future<void> remove(String name) async {
    try {
      await _file(name).delete();
    } on FileSystemException {
      // Already gone.
    }
  }

  Future<void> _cleanUp() async {
    try {
      if (!await _folder.exists()) {
        return;
      }

      final kept = <(File, FileStat)>[];
      await for (final entry in _folder.list()) {
        if (entry is! File) {
          continue;
        }

        final stat = await entry.stat();
        if (entry.path.endsWith('.part') || _time.difference(stat.modified) > keep) {
          await entry.delete();
        } else {
          kept.add((entry, stat));
        }
      }

      kept.sort((a, b) => b.$2.modified.compareTo(a.$2.modified));
      var total = 0;
      for (final (file, stat) in kept) {
        total += stat.size;
        if (total > maxBytes) {
          await file.delete();
        }
      }
    } on FileSystemException {
      // Tried again at the next start.
    }
  }
}

/// Null (in tests): photos are only kept in memory.
final photoStoreProvider = Provider<PhotoStore?>((_) => null);

/// A public photo from [store], or downloaded and then kept there.
@immutable
class StoredPhoto extends ImageProvider<StoredPhoto> {
  const StoredPhoto(this.url, {required this.name, required this.store, this.client});

  final String url;
  final String name;
  final PhotoStore store;

  /// Another client, for tests.
  final HttpClient Function()? client;

  static final _client = HttpClient()..autoUncompress = false;

  /// Far above the largest photo the server makes.
  static const _mostBytes = 5 * 1024 * 1024;

  @override
  Future<StoredPhoto> obtainKey(ImageConfiguration configuration) => SynchronousFuture(this);

  @override
  ImageStreamCompleter loadImage(StoredPhoto key, ImageDecoderCallback decode) =>
      MultiFrameImageStreamCompleter(codec: _load(decode), scale: 1, debugLabel: url);

  Future<ui.Codec> _load(ImageDecoderCallback decode) async {
    try {
      if (await store.read(name) case final kept?) {
        try {
          return await decode(await ui.ImmutableBuffer.fromUint8List(kept));
        } on Exception {
          await store.remove(name);
        }
      }

      final bytes = await _download();
      final codec = await decode(await ui.ImmutableBuffer.fromUint8List(bytes));
      // Only what really is a picture.
      unawaited(store.write(name, bytes));
      return codec;
    } on Object {
      // Otherwise the failure would stay in memory and the photo never be asked for again.
      scheduleMicrotask(() => PaintingBinding.instance.imageCache.evict(this));
      rethrow;
    }
  }

  Future<Uint8List> _download() async {
    final uri = Uri.parse(url);
    final request = await (client?.call() ?? _client).getUrl(uri);
    final response = await request.close();
    if (response.statusCode != HttpStatus.ok) {
      await response.drain<void>();
      throw NetworkImageLoadException(statusCode: response.statusCode, uri: uri);
    }

    final builder = BytesBuilder(copy: false);
    await for (final chunk in response) {
      builder.add(chunk);
      if (builder.length > _mostBytes) {
        throw HttpException('Too large for a photo', uri: uri);
      }
    }

    final bytes = builder.takeBytes();
    if (bytes.isEmpty || (response.contentLength >= 0 && response.contentLength != bytes.length)) {
      throw HttpException('Incomplete photo', uri: uri);
    }

    return bytes;
  }

  @override
  bool operator ==(Object other) => other is StoredPhoto && other.url == url;

  @override
  int get hashCode => url.hashCode;
}
