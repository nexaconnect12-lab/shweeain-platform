import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

const webPageChannel = MethodChannel('shweeain/web_page');

/// Opens a web page in the browser (MainActivity.kt); false when the device cannot. iOS has no code for it yet, so it
/// answers false there and the caller shows the address.
Future<bool> openWebPage(Uri page) async {
  try {
    return await webPageChannel.invokeMethod<bool>('open', '$page') ?? false;
  } on PlatformException {
    return false;
  } on MissingPluginException {
    return false;
  }
}

final openWebPageProvider = Provider<Future<bool> Function(Uri)>((ref) => openWebPage);

/// Opens [page]; where the device cannot, shows its address, which can still be typed into a browser.
Future<void> openPageOrShowAddress(BuildContext context, WidgetRef ref, Uri page) async {
  final messenger = ScaffoldMessenger.of(context);
  if (!await ref.read(openWebPageProvider)(page)) {
    messenger.showSnackBar(SnackBar(content: Text('$page')));
  }
}
