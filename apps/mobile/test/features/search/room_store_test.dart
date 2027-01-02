import 'dart:io';

import 'package:flutter_test/flutter_test.dart';
import 'package:shweeain_mobile/features/search/data/room_store.dart';

void main() {
  late Directory folder;
  var now = DateTime(2027, 1, 2);
  RoomStore store() => RoomStore(File('${folder.path}/rooms.json'), now: () => now);

  setUp(() {
    now = DateTime(2027, 1, 2);
    folder = Directory.systemTemp.createTempSync('room-store-test');
  });
  tearDown(() => folder.deleteSync(recursive: true));

  test('keeps the rooms for three days', () async {
    expect(await store().read(), isNull);
    await store().write([
      {'listingId': '1'},
    ]);
    now = now.add(const Duration(days: 3));
    final kept = await store().read();
    expect(kept!.items, [
      {'listingId': '1'},
    ]);
    expect(kept.at.toLocal(), DateTime(2027, 1, 2));
    now = now.add(const Duration(minutes: 1));
    expect(await store().read(), isNull);
  });

  test('a damaged or empty file is none', () async {
    for (final text in [
      '{"at": "2027-01',
      '[]',
      '{"at": "x", "items": [1]}',
      '{"at": "2027-01-02T00:00:00", "items": []}',
    ]) {
      File('${folder.path}/rooms.json').writeAsStringSync(text);
      expect(await store().read(), isNull, reason: text);
    }
  });
}
