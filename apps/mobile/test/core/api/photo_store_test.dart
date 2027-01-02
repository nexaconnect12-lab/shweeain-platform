import 'dart:async';
import 'dart:io';
import 'dart:typed_data';
import 'dart:ui' as ui;

import 'package:flutter/painting.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:shweeain_mobile/core/api/photo_store.dart';

const _name = '00000000-0000-7000-8000-000000000901-medium';

void main() {
  TestWidgetsFlutterBinding.ensureInitialized();
  late Directory folder;
  var now = DateTime(2027, 1, 2);
  PhotoStore store({int maxBytes = 1000}) => PhotoStore(folder, maxBytes: maxBytes, now: () => now);

  setUp(() {
    now = DateTime.now();
    folder = Directory.systemTemp.createTempSync('photo-store-test');
  });
  tearDown(() => folder.deleteSync(recursive: true));

  test('keeps a photo for three days', () async {
    await store().write(_name, Uint8List.fromList([1, 2, 3]));
    expect(await store().read(_name), [1, 2, 3]);
    now = now.add(const Duration(days: 2));
    expect(await store().read(_name), [1, 2, 3]);
    now = now.add(const Duration(days: 2));
    expect(await store().read(_name), isNull);
    expect(folder.listSync(), isEmpty);
  });

  test('a start keeps the newest photos up to the limit and removes half-written files', () async {
    for (var i = 0; i < 5; i++) {
      final file = File('${folder.path}/p$i')..writeAsBytesSync(Uint8List(400));
      file.setLastModifiedSync(now.subtract(Duration(hours: i)));
    }

    File('${folder.path}/p9.1.part').writeAsBytesSync([1]);
    await store().read('p0');
    expect(folder.listSync().map((f) => f.uri.pathSegments.last).toSet(), {'p0', 'p1'});
  });

  test('a name that is none is never a path', () async {
    await store().write('../outside', Uint8List(1));
    expect(await store().read('../outside'), isNull);
    expect(File('${folder.path}/../outside').existsSync(), isFalse);
  });

  test('a photo is downloaded once; a damaged file and a failed download are asked for again', () async {
    final recorder = ui.PictureRecorder();
    Canvas(recorder).drawRect(const Rect.fromLTWH(0, 0, 4, 4), Paint());
    final image = await recorder.endRecording().toImage(4, 4);
    final png = (await image.toByteData(format: ui.ImageByteFormat.png))!.buffer.asUint8List();

    var asked = 0;
    var status = 404;
    await HttpOverrides.runZoned(() async {
      final server = await HttpServer.bind(InternetAddress.loopbackIPv4, 0);
      addTearDown(() => server.close(force: true));
      server.listen((request) {
        asked++;
        request.response.statusCode = status;
        if (status == 200) {
          request.response.add(png);
        }

        unawaited(request.response.close());
      });
      // As after a new start: nothing in memory.
      Future<ui.Image> show() {
        imageCache
          ..clear()
          ..clearLiveImages();
        final done = Completer<ui.Image>();
        StoredPhoto(
              'http://127.0.0.1:${server.port}/p',
              name: _name,
              store: store(maxBytes: 100000),
              client: HttpClient.new,
            )
            .resolve(ImageConfiguration.empty)
            .addListener(
              ImageStreamListener((info, _) => done.complete(info.image), onError: (e, _) => done.completeError(e)),
            );
        return done.future;
      }

      await expectLater(show(), throwsA(isA<NetworkImageLoadException>()));
      status = 200;
      expect((await show()).width, 4);
      final file = File('${folder.path}/$_name');
      // The photo is shown first and stored afterwards.
      Future<void> stored() async {
        for (var i = 0; i < 300 && !(file.existsSync() && file.lengthSync() == png.length); i++) {
          await Future<void>.delayed(const Duration(milliseconds: 10));
        }

        expect(file.lengthSync(), png.length);
      }

      await stored();

      expect((await show()).width, 4);
      expect(asked, 2);
      file.writeAsBytesSync([1, 2, 3]);
      expect((await show()).width, 4);
      expect(asked, 3);
      await stored();
    }, createHttpClient: (context) => _RealHttp().createHttpClient(context));
  });
}

/// The test binding answers every request with 400 otherwise.
class _RealHttp extends HttpOverrides {}
