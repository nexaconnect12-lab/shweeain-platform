import 'dart:convert';
import 'dart:io';
import 'dart:math';
import 'dart:ui' as ui;

import 'package:crypto/crypto.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:integration_test/integration_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:shweeain_mobile/app/app.dart';
import 'package:shweeain_mobile/core/auth/auth_config.dart';
import 'package:shweeain_mobile/core/auth/authenticator.dart';
import 'package:shweeain_mobile/core/settings/app_settings.dart';
import 'package:shweeain_mobile/core/settings/app_settings_store.dart';
import 'package:shweeain_mobile/features/post/state/post_state.dart';
import 'package:shweeain_mobile/features/post/ui/wizard_widgets.dart';
import 'package:shweeain_mobile/features/search/ui/filters_page.dart';
import 'package:shweeain_mobile/features/search/ui/search_page.dart';
import 'package:shweeain_mobile/l10n/generated/app_localizations.dart';

/// The app on an emulator against the real services (K-185). Started by `node scripts/e2e/run.mjs`, never by hand:
/// the runner makes the services, the two members and the settings.
///
/// Two things are replaced, because no test can tap them: the browser of the sign-in (the real Keycloak pages are filled
/// in over HTTP, [_FormAuthenticator]) and Android's photo chooser. Everything else is the app as people use it.
void main() {
  final binding = IntegrationTestWidgetsFlutterBinding.ensureInitialized();
  final l10n = lookupAppLocalizations(const Locale('en'));

  testWidgets('a member posts a room, another finds it and writes, and gets an answer', (tester) async {
    // Another room, rent and photo in every run: the same ad again would wait for a moderator.
    final number = Random().nextInt(900000) + 100000;
    final rent = '${500 + number % 499}';
    final title = 'Synthetic room $number';
    final question = 'Is room $number still free?';
    final answer = 'Yes, room $number is free.';
    final app = _App(tester, l10n);

    // A guest sees the newest rooms and opens one.
    await app.start();
    await app.see(find.text(l10n.homeNewestTitle));
    await app.see(find.byType(ResultCard));
    await app.tap(find.byType(ResultCard).first);
    await app.see(find.text(l10n.detailContact));
    await app.back();

    // The advertiser signs in, sets up the profile and accepts the declarations.
    await app.signIn('advertiser');
    await app.tap(find.text(l10n.advertiserProfileTitle));
    await app.tap(find.text(l10n.advertiserTypeOwner));
    await app.tap(find.text(l10n.saveButton));
    await app.tap(find.text(l10n.declarationsOpen));
    await app.tap(find.text(l10n.declarationsAgree));
    await app.tap(find.text(l10n.declarationsAccept));
    await app.see(find.text(l10n.readyTitle));

    // The ad, question by question.
    await app.tab(l10n.tabPost);
    await app.tap(find.text(l10n.postNewAd));
    await app.acceptTerms();
    await app.type(l10n.postalCodeLabel, '990002');
    await app.tap(find.text(l10n.postalLookUp));
    await app.see(find.textContaining('Synthetic Cedar Road'));
    await app.type(l10n.unitNumberLabel, '${number ~/ 10000}-${number % 10000}');
    await app.next();
    await app.choose(l10n.propertyTypeLabel, 'Condo');
    await app.next();
    await app.tap(find.text(l10n.roomAdd));
    await app.choose(l10n.bathroomLabel, 'Shared bathroom');
    await app.next();
    await app.choose(l10n.arrangementLabel, 'Whole room');
    await app.type(l10n.rentLabel, rent);
    await app.choose(l10n.priceBasisLabel, l10n.basisPerRoom);
    await app.next();
    await app.tap(find.text(l10n.availableFromPick));
    await app.tap(find.text('OK'));
    await app.next();
    await app.see(find.text(l10n.amenitiesIntro));
    await app.next();
    await app.tap(find.text(l10n.photosAdd));
    await app.see(find.text(l10n.photoCover));
    await app.next();
    await app.type(l10n.titleEnLabel, title);
    await app.next();
    // The chat is always on, so nothing needs to be chosen here.
    await app.see(find.text(l10n.contactChatAlways));
    await app.next();
    await app.tap(find.widgetWithText(FilledButton, l10n.publishButton));
    await app.see(find.text(l10n.publishedLiveTitle));
    await app.signOut();

    // The other member finds it in the search (through the message broker and the indexer) and writes.
    await app.signIn('tenant');
    await app.tab(l10n.tabSearch);
    await app.refreshUntil(find.text(title));

    // Near a postal code: about 2.4 km away, so not within the 2 km offered first, but within 3 km, with the distance.
    await app.tap(find.text(l10n.placeSearchLabel));
    await app.tap(find.widgetWithText(Tab, l10n.postalCodeLabel));
    await tester.enterText(find.widgetWithText(TextField, l10n.postalCodeLabel), '990001');
    await app.see(find.text(l10n.filtersShowCount(1)));
    await app.tap(find.text(l10n.searchDistanceKilometres('3')));
    await app.tap(find.text(l10n.filtersShowCount(3)));
    await app.see(find.text(l10n.sortNearestPoint));
    // The distance first: the title is also on the page before, which is still there while this one slides in.
    await app.scrollTo(find.textContaining(RegExp(r'^About 2\.\d km from 990001')));
    await app.scrollTo(find.text(title));
    await app.back();

    // The filters: what the ad states finds it, and leaves out the made-up rooms, which have no photos.
    await app.scrollTo(find.text(l10n.homeSeeAll));
    await app.tap(find.text(l10n.homeSeeAll));
    await app.tap(find.text(l10n.searchFilters));
    await app.filter(l10n.factBathroom, [l10n.bathroomShared]);
    await app.filter(l10n.filterAdvertiser, [l10n.advertiserTypeOwner, l10n.filterHasPhotos]);
    await app.see(find.textContaining(RegExp(r'^Show \d+ room')));
    await app.tap(find.byType(ShowRoomsButton));
    await app.see(find.text(title));
    expect(find.text('Bed space for working professionals'), findsNothing);

    // On the map its price stands in the square of the home; the card of the icon opens the ad.
    await app.tap(find.text(l10n.mapTitle));
    await app.tap(find.text('S\$$rent'));
    await app.see(find.text(title));
    await app.back();

    // Its photos are swiped right on the card, without opening the ad.
    await app.see(find.text('1 / 2'));
    await tester.fling(find.byType(PageView).hitTestable(), const Offset(-300, 0), 1000);
    await app.see(find.text('2 / 2'));
    expect(find.text(l10n.detailContact), findsNothing);

    // What the ad does not state never matches. The server counts, so it knows every one of these filters.
    await app.tap(find.text(l10n.searchFiltersActive(3)));

    // Search words: every one must be in the title or the town name.
    final words = find.widgetWithText(TextField, l10n.filterWords);
    for (final (text, rooms) in [('$number xylophone', 0), ('synthetic $number', 1), ('xylophone', 0), ('', 1)]) {
      await tester.ensureVisible(words);
      await tester.enterText(words, text);
      await app.see(find.text(l10n.filtersShowCount(rooms)));
    }

    await app.filter(l10n.factFurnishing, [l10n.furnishingFull]);
    await app.filter(l10n.factBed, [l10n.bedQueen]);
    await app.filter(l10n.detailRules, [l10n.valueNotAllowed, l10n.valueNo]);
    await app.see(find.text(l10n.filtersShowCount(0)));
    await app.tap(find.byType(CloseButton));
    await app.tap(find.text(title));
    await app.see(find.textContaining('S\$$rent'));
    await app.tap(find.text(l10n.detailContact));
    await app.tap(find.text(l10n.contactMessage));
    await app.send(question);
    await app.acceptTerms();
    await app.sent();
    await app.see(find.text(question));
    await app.signOut();

    // The advertiser reads it and answers.
    await app.signIn('advertiser');
    await app.tab(l10n.tabMessages);
    await app.tap(find.text(title));
    await app.see(find.text(question));

    await app.see(find.text(l10n.messagesAnswerAvailable));

    // With a reaction and a reply that quotes the question.
    final liked = find.byWidgetPredicate((w) => w is Text && w.semanticsLabel == l10n.messagesYou('👍'));
    await app.hold(find.text(question));
    await app.tap(find.text('👍'));
    await app.see(liked);
    await app.hold(find.text(question));
    await app.tap(find.text(l10n.messagesReply));
    await app.send(answer);
    await app.sent();
    await app.see(find.text(answer));
    await app.see(find.text(l10n.messagesOther(question)));

    // Closed and opened again: still signed in, with a renewed token, and the messages are there.
    await app.start();
    await app.tab(l10n.tabMessages);
    await app.tap(find.text(title));
    await app.see(find.text(answer));
    await app.see(find.text(l10n.messagesOther(question)));
    await app.see(liked);

    // Edited: the new text is there with a note.
    final edited = '$answer It has a window.';
    await app.hold(find.text(answer));
    await app.tap(find.text(l10n.messagesEdit));
    await tester.enterText(find.byType(TextField), edited);
    await app.tap(find.byTooltip(l10n.saveButton));
    await app.see(find.text(edited));
    await app.see(find.textContaining(l10n.messagesEdited));

    // Deleted for this person: gone, also after loading it again.
    await app.hold(find.text(edited));
    await app.tap(find.text(l10n.messagesDeleteForMe));
    await app.tap(find.widgetWithText(FilledButton, l10n.messagesDeleteForMe));
    await app.gone(find.text(edited));
    await app.start();
    await app.tab(l10n.tabMessages);
    await app.tap(find.text(title));
    await app.see(find.text(question));
    expect(find.text(edited), findsNothing);

    // Deleted for everyone: a note stays, also after loading it again.
    await app.send('A mistake $number');
    await app.sent();
    await app.see(find.text('A mistake $number'));
    await app.hold(find.text('A mistake $number'));
    await app.tap(find.text(l10n.messagesDeleteForAll));
    await app.tap(find.widgetWithText(FilledButton, l10n.messagesDeleteForAll));
    await app.see(find.text(l10n.messagesDeleted));
    await app.start();
    await app.tab(l10n.tabMessages);
    await app.tap(find.text(title));
    await app.see(find.text(l10n.messagesDeleted));
    expect(find.text('A mistake $number'), findsNothing);

    // Without this the computer's side does not call the run passed: Flutter reports a timeout as a success.
    binding.reportData = {'finished': true};
  }, timeout: const Timeout(Duration(minutes: 8)));
}

/// Steps on the screen. Every step waits for what it needs, because real answers take as long as they take.
class _App {
  _App(this.tester, this.l10n);

  final WidgetTester tester;
  final AppLocalizations l10n;
  int _starts = 0;

  Future<void> start() async {
    await tester.pumpWidget(const SizedBox());
    await tester.pumpWidget(
      ProviderScope(
        key: ValueKey(_starts++),
        overrides: [
          storedAppSettingsProvider.overrideWithValue(const AppSettings(locale: Locale('en'))),
          authenticatorProvider.overrideWith((ref) => _FormAuthenticator(ref.watch(authConfigProvider))),
          photoPickerProvider.overrideWithValue(_PaintedPhoto()),
        ],
        child: const ShweEainApp(),
      ),
    );
    await see(find.text(l10n.tabAccount));
  }

  Future<void> wait([int milliseconds = 100]) => tester.pump(Duration(milliseconds: milliseconds));

  Future<void> see(Finder finder, {int seconds = 30}) async {
    final end = DateTime.now().add(Duration(seconds: seconds));
    while (finder.evaluate().isEmpty) {
      if (DateTime.now().isAfter(end)) {
        final shown = find.byType(Text).hitTestable().evaluate().map((e) => (e.widget as Text).data).nonNulls;
        fail('Not on the screen after $seconds seconds: $finder\nThe screen shows: ${shown.join(' | ')}');
      }

      await wait();
    }
  }

  /// Waits for [finder], scrolls to it, waits until nothing covers or moves it, and taps it.
  Future<void> tap(Finder finder) => _press(finder, tester.tap);

  /// The same with a long press.
  Future<void> hold(Finder finder) => _press(finder, (target) async {
    // The opened sheet cancels the touch, which the test tool drops as if it came from the emulator's screen; the
    // message would then wait for the end of that touch and ignore the next one.
    final binding = IntegrationTestWidgetsFlutterBinding.instance..shouldPropagateDevicePointerEvents = true;
    await tester.longPress(target);
    binding.shouldPropagateDevicePointerEvents = false;
  });

  Future<void> gone(Finder finder) async {
    final end = DateTime.now().add(const Duration(seconds: 15));
    while (finder.evaluate().isNotEmpty) {
      if (DateTime.now().isAfter(end)) {
        fail('Still on the screen: $finder');
      }

      await wait();
    }
  }

  Future<void> _press(Finder finder, Future<void> Function(FinderBase<Element>) press) async {
    await see(finder);
    final end = DateTime.now().add(const Duration(seconds: 15));
    Offset? before;
    for (;;) {
      final target = finder.evaluate().isEmpty ? null : finder.last;
      if (target != null) {
        await tester.ensureVisible(target);
        await wait();
        final free = target.hitTestable().evaluate().isNotEmpty;
        final at = target.evaluate().isEmpty ? null : tester.getCenter(target);
        if (free && at != null && at == before) {
          await press(target);
          await wait(300);
          return;
        }

        before = free ? at : null;
      }

      if (DateTime.now().isAfter(end)) {
        fail('Cannot be tapped: $finder');
      }

      await wait();
    }
  }

  Future<void> tab(String name) => tap(find.descendant(of: find.byType(NavigationBar), matching: find.text(name)));

  Future<void> back() async {
    await tester.pageBack();
    await wait(500);
  }

  Finder _question(String label) => find.byWidgetPredicate((w) => w is Question && w.label == label);

  Future<void> type(String label, String text) async {
    final field = find.descendant(of: _question(label), matching: find.byType(TextField));
    await tap(field);
    await tester.enterText(field, text);
    await wait(300);
  }

  Future<void> choose(String label, String answer) =>
      tap(find.descendant(of: _question(label), matching: find.text(answer)));

  Future<void> next() async {
    FocusManager.instance.primaryFocus?.unfocus();
    await tap(find.widgetWithText(FilledButton, l10n.wizardNext));
  }

  Future<void> acceptTerms() async {
    await tap(find.text(l10n.termsAgree));
    await tap(find.widgetWithText(FilledButton, l10n.termsAccept));
  }

  Future<void> send(String text) async {
    final field = find.byType(TextField);
    await tap(field);
    await tester.enterText(field, text);
    await tap(find.byTooltip(l10n.messagesSend));
  }

  /// Waits until the last message is on the server: until then its text stands in the field, where [see] finds it too.
  Future<void> sent() => see(find.byWidgetPredicate((w) => w is EditableText && w.controller.text.isEmpty));

  Future<void> signIn(String member) async {
    _FormAuthenticator.member = member;
    await _account();
    await tap(find.widgetWithText(FilledButton, l10n.signInButton));
    await see(find.text(l10n.signedInTitle));
  }

  /// The first page of the Account tab: a second tap leaves the page that was open there.
  Future<void> _account() async {
    await tab(l10n.tabAccount);
    await tab(l10n.tabAccount);
    await _top();
  }

  Future<void> _top() async {
    final page = find.byType(Scrollable).hitTestable().first;
    tester.state<ScrollableState>(page).position.jumpTo(0);
    await wait(300);
  }

  Future<void> signOut() async {
    await _account();
    await tap(find.widgetWithText(ListTile, l10n.signOutButton));
    await tap(find.widgetWithText(TextButton, l10n.signOutButton));
    final end = DateTime.now().add(const Duration(seconds: 30));
    while (find.text(l10n.signOutButton).evaluate().isNotEmpty && DateTime.now().isBefore(end)) {
      await wait();
    }

    await _top();
    await see(find.widgetWithText(FilledButton, l10n.signInButton));
  }

  /// Opens a group on the filter page and taps each choice in it.
  Future<void> filter(String group, List<String> choices) async {
    await tap(find.text(group));
    for (final choice in choices) {
      await tap(find.text(choice));
    }
  }

  /// Scrolls a long page down until [finder] is there.
  Future<void> scrollTo(Finder finder) async {
    for (var i = 0; i < 40 && finder.evaluate().isEmpty; i++) {
      await tester.drag(find.byType(Scrollable).hitTestable().first, const Offset(0, -400));
      await wait(300);
    }

    await see(finder, seconds: 1);
  }

  /// Pulls the home page down until [finder] is there.
  Future<void> refreshUntil(Finder finder) async {
    for (var i = 0; i < 15 && finder.evaluate().isEmpty; i++) {
      await tester.fling(find.byType(RefreshIndicator).hitTestable().first, const Offset(0, 500), 1500);
      for (var n = 0; n < 20 && finder.evaluate().isEmpty; n++) {
        await wait();
      }
    }

    await see(finder, seconds: 1);
  }
}

/// Signs in on the real Keycloak pages without a browser: authorisation code with PKCE, as the app does. Renewing the
/// token is the app's own code (AppAuth).
class _FormAuthenticator extends AppAuthAuthenticator {
  _FormAuthenticator(this._config) : super(_config);

  static String member = '';
  static const _names = {
    'advertiser': String.fromEnvironment('E2E_ADVERTISER_NAME'),
    'tenant': String.fromEnvironment('E2E_TENANT_NAME'),
  };
  static const _passwords = {
    'advertiser': String.fromEnvironment('E2E_ADVERTISER_PASSWORD'),
    'tenant': String.fromEnvironment('E2E_TENANT_PASSWORD'),
  };

  final AuthConfig _config;

  Uri _endpoint(String name) => Uri.parse('${_config.issuer}/protocol/openid-connect/$name');

  @override
  Future<AuthTokens?> signIn({required String language, bool confirmIdentity = false}) async {
    final random = Random.secure();
    final verifier = base64Url.encode(List.generate(48, (_) => random.nextInt(256))).replaceAll('=', '');
    final client = HttpClient();
    try {
      final page = await (await client.getUrl(
        _endpoint('auth').replace(
          queryParameters: {
            'client_id': _config.clientId,
            'redirect_uri': _config.redirectUrl,
            'response_type': 'code',
            'scope': AuthConfig.scopes.join(' '),
            'code_challenge': base64Url.encode(sha256.convert(ascii.encode(verifier)).bytes).replaceAll('=', ''),
            'code_challenge_method': 'S256',
            'ui_locales': language,
          },
        ),
      )).close();
      final html = await utf8.decodeStream(page);
      final action = RegExp(r'<form[^>]*action="([^"]+)"').firstMatch(html)?.group(1);
      if (action == null) {
        throw StateError('No sign-in form (status ${page.statusCode}).');
      }

      final login = await _post(client, Uri.parse(action.replaceAll('&amp;', '&')), {
        'username': _names[member]!,
        'password': _passwords[member]!,
      }, cookies: page.cookies);
      final code = Uri.tryParse(login.headers.value('location') ?? '')?.queryParameters['code'];
      await login.drain<void>();
      if (code == null) {
        throw StateError('The sign-in was refused (status ${login.statusCode}).');
      }

      final exchange = await _post(client, _endpoint('token'), {
        'grant_type': 'authorization_code',
        'client_id': _config.clientId,
        'redirect_uri': _config.redirectUrl,
        'code': code,
        'code_verifier': verifier,
      });
      final json = jsonDecode(await utf8.decodeStream(exchange)) as Map<String, Object?>;
      final access = json['access_token']! as String;
      return AuthTokens(
        accessToken: access,
        expiresAt: DateTime.now().add(Duration(seconds: json['expires_in']! as int)),
        refreshToken: json['refresh_token'] as String?,
        idToken: json['id_token'] as String?,
        subject: AppAuthAuthenticator.subjectOf(access),
      );
    } finally {
      client.close(force: true);
    }
  }

  /// The browser would end the Keycloak session; here there is none to open.
  @override
  Future<void> endSession(String idToken) async {}

  static Future<HttpClientResponse> _post(
    HttpClient client,
    Uri address,
    Map<String, String> form, {
    List<Cookie> cookies = const [],
  }) async {
    final request = await client.postUrl(address);
    request
      ..followRedirects = false
      ..cookies.addAll(cookies)
      ..headers.contentType = ContentType('application', 'x-www-form-urlencoded', charset: 'utf-8')
      ..write(Uri(queryParameters: form).query);
    return request.close();
  }
}

/// Two made-up photos, painted on the device in other colours each time.
class _PaintedPhoto implements PhotoPicker {
  @override
  Future<List<PickedPhoto>> pick({required int max}) async => [await _paint(), await _paint()];

  Future<PickedPhoto> _paint() async {
    final recorder = ui.PictureRecorder();
    ui.Canvas(recorder)
      ..drawRect(const Rect.fromLTWH(0, 0, 800, 600), Paint()..color = Color(0xFF000000 | Random().nextInt(0x1000000)))
      ..drawRect(const Rect.fromLTWH(120, 320, 420, 180), Paint()..color = const Color(0xFF7A5C46));
    final image = await recorder.endRecording().toImage(800, 600);
    final bytes = await image.toByteData(format: ui.ImageByteFormat.png);
    return PickedPhoto(bytes!.buffer.asUint8List(), 'image/png');
  }
}
