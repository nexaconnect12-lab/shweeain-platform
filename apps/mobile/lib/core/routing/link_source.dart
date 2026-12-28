import 'dart:async';

import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

const linkChannel = MethodChannel('shweeain/links');

/// Links to our website that the phone opened with the app (LinkActivity.kt, MainActivity.kt), the one that started the
/// app included. Each comes once. iOS has no code for it yet, so nothing comes there.
Stream<Uri> openedLinks() {
  late final StreamController<Uri> links;

  Future<void> take() async {
    try {
      final link = Uri.tryParse(await linkChannel.invokeMethod<String>('take') ?? '');
      if (link != null && link.hasScheme && !links.isClosed) {
        links.add(link);
      }
    } on PlatformException {
      // The app opens as usual.
    } on MissingPluginException {
      // Not on this device.
    }
  }

  links = StreamController<Uri>(
    onListen: () {
      linkChannel.setMethodCallHandler((call) async {
        if (call.method == 'arrived') {
          await take();
        }
      });
      unawaited(take());
    },
    onCancel: () {
      linkChannel.setMethodCallHandler(null);
      unawaited(links.close());
    },
  );
  return links.stream;
}

final openedLinksProvider = Provider<Stream<Uri>>((_) => openedLinks());
