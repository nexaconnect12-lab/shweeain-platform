import 'dart:convert';
import 'dart:io';

import 'package:flutter_riverpod/flutter_riverpod.dart';

/// The newest rooms as the server last sent them, for a start without internet. Public ads only, in the app's
/// temporary folder; every failure only means that there are none.
class RoomStore {
  RoomStore(this._file, {this.keep = const Duration(days: 3), this._now});

  factory RoomStore.ofDevice() => RoomStore(File('${Directory.systemTemp.path}/newest-rooms.json'));

  final File _file;

  /// Short, as for photos: ads end and change.
  final Duration keep;

  final DateTime Function()? _now;
  DateTime get _time => (_now ?? DateTime.now)();

  Future<({DateTime at, List<Object?> items})?> read() async {
    try {
      final json = jsonDecode(await _file.readAsString());
      final at = json is Map ? DateTime.tryParse('${json['at']}') : null;
      final items = json is Map ? json['items'] : null;
      if (at == null || items is! List || items.isEmpty || _time.difference(at).abs() > keep) {
        return null;
      }

      return (at: at, items: items);
    } on FileSystemException {
      return null;
    } on FormatException {
      return null;
    }
  }

  Future<void> write(List<Object?> items) async {
    try {
      // First under another name: a half-written file never takes the place of a whole one.
      final part = File('${_file.path}.part');
      await part.writeAsString(jsonEncode({'at': _time.toUtc().toIso8601String(), 'items': items}));
      await part.rename(_file.path);
    } on FileSystemException {
      // No room: the next start without internet shows the usual message.
    }
  }
}

/// Null (in tests): nothing is kept.
final roomStoreProvider = Provider<RoomStore?>((_) => null);
