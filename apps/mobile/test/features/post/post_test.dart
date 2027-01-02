import 'dart:async';
import 'dart:convert';
import 'dart:typed_data';

import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:shweeain_mobile/features/post/data/description_template.dart';
import 'package:shweeain_mobile/features/post/data/missing_answers.dart';
import 'package:shweeain_mobile/features/post/data/post_models.dart';
import 'package:shweeain_mobile/features/post/state/post_state.dart';
import 'package:shweeain_mobile/features/post/ui/wizard_widgets.dart';
import 'package:shweeain_mobile/l10n/generated/app_localizations.dart';

import '../../helpers/fake_api.dart';
import '../../helpers/fake_auth.dart';
import '../../helpers/test_app.dart';

/// A 1x1 PNG: a real image, so thumbnails decode in tests.
final _png = base64Decode(
  'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==',
);

class _FakePicker implements PhotoPicker {
  int picks = 0;
  int count = 2;

  @override
  Future<List<PickedPhoto>> pick({required int max}) async {
    picks++;
    // The last byte tells them apart; what stands after the picture is ignored.
    return [
      for (var i = 0; i < count && i < max; i++) PickedPhoto(Uint8List.fromList([..._png, i]), 'image/png'),
    ];
  }
}

Map<String, Object?> get _complete => {
  'countryCode': 'SG',
  'postalCode': '990002',
  'property': {'propertyType': 'hdb', 'flatType': 'four_room', 'ownerStaying': 'yes'},
  'rooms': [
    {'roomType': 'common', 'bathroomType': 'shared', 'furnishing': 'full', 'maxOccupancy': 2},
  ],
  'offer': {
    'arrangement': 'whole_room',
    'roomIndexes': [0],
    'priceAmount': 850,
    'priceBasis': 'per_room',
    'deposit': {'status': 'required', 'months': 1},
    'utilities': {'status': 'included'},
    'availableFrom': '2027-01-15',
    'minLeaseMonths': 6,
    'cooking': 'light',
    'smoking': 'not_allowed',
  },
  'text': {'titleEn': 'Common room near Test Central'},
  'contactChannels': ['in_app_chat'],
};

/// The rows of the Post tab begin with "My ads" and "My room requests"; only drafts can be deleted there.
final _firstDraft = find.ancestor(of: find.byTooltip('Delete draft'), matching: find.byType(ListTile)).first;

void main() {
  /// Opens the Post tab signed in, with a ready advertiser profile unless [ready] is false.
  Future<FakeApi> openPost(
    WidgetTester tester, {
    bool signedIn = true,
    bool ready = true,
    FakeApi? api,
    _FakePicker? picker,
  }) async {
    final fake = api ?? FakeApi();
    if (ready) {
      fake.profile
        ..advertiserType = 'owner'
        ..acceptedVersion = 1;
    }

    await pumpApp(
      tester,
      api: fake,
      size: const Size(400, 2000),
      tokenStore: MemoryTokenStore(refreshToken: signedIn ? 'stored' : null),
      overrides: [
        autosaveDelayProvider.overrideWithValue(const Duration(milliseconds: 300)),
        photoPickerProvider.overrideWithValue(picker ?? _FakePicker()),
      ],
    );
    await tester.tap(find.text('Post').last);
    await tester.pumpAndSettle();
    return fake;
  }

  /// Waits past the autosave delay.
  Future<void> autosave(WidgetTester tester) async {
    await tester.pump(const Duration(seconds: 1));
    await tester.pumpAndSettle();
  }

  Future<void> next(WidgetTester tester) async {
    await tester.tap(find.widgetWithText(FilledButton, 'Next'));
    await tester.pumpAndSettle();
  }

  List<Map<String, Object?>> saves(FakeApi api) => [
    for (final r in api.requests)
      if (r.method == 'PUT' && r.url.path.startsWith('/listings/v1/drafts/'))
        jsonDecode(r.body) as Map<String, Object?>,
  ];

  group('AI help (ADR-0027)', () {
    /// A draft with [data] opened on the text step.
    Future<FakeApi> openText(
      WidgetTester tester,
      Map<String, Object?> data, {
      void Function(FakeApi api)? setUp,
    }) async {
      final api = FakeApi()..ai.available = true;
      setUp?.call(api);
      const id = '00000000-0000-7000-8000-0000000000e1';
      api.post.drafts[id] = {
        'id': id,
        'version': 1,
        'data': {...data, 'step': 7},
        'unit': '05-123',
      };
      await openPost(tester, api: api);
      await tester.tap(_firstDraft);
      await tester.pumpAndSettle();
      expect(find.text('Title and description'), findsOneWidget);
      return api;
    }

    testWidgets('without it on the server only the template is offered', (tester) async {
      await openText(tester, _complete, setUp: (api) => api.ai.available = false);
      expect(find.text('Write it for me'), findsOneWidget);
      expect(find.text('AI help'), findsNothing);
    });

    testWidgets('a proposal changes the ad only when it is taken over', (tester) async {
      final api = await openText(tester, _complete);
      expect(find.textContaining('sent to the AI company Anthropic in the USA'), findsOneWidget);
      expect(find.text('5 AI requests left today'), findsOneWidget);
      expect(api.ai.asked, isEmpty);

      await tester.tap(find.text('Write with AI'));
      await tester.pumpAndSettle();
      expect(api.ai.asked.single['task'], 'write');
      expect((api.ai.asked.single['data']! as Map).containsKey('unitNumber'), isFalse);
      expect(find.text('AI title'), findsOneWidget);
      await tester.tap(find.text('Keep mine'));
      await autosave(tester);
      expect(find.text('AI title'), findsNothing);
      expect(saves(api), isEmpty);

      expect(find.text('4 AI requests left today'), findsOneWidget);
      await tester.tap(find.text('Write with AI'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Use this text'));
      await autosave(tester);
      expect((saves(api).last['data']! as Map)['text'], {
        'titleMy': 'AI ခေါင်းစဉ်',
        'titleEn': 'AI title',
        'descriptionMy': 'AI ဖော်ပြချက်',
        'descriptionEn': 'AI description',
      });
      expect((saves(api).last['data']! as Map)['unitNumber'], '05-123');
    });

    testWidgets('a translation fills the other language and leaves the text itself', (tester) async {
      final api = await openText(tester, _complete);
      expect(find.text('Translate to English'), findsNothing);
      await tester.tap(find.text('Translate to Myanmar'));
      await tester.pumpAndSettle();
      expect((api.ai.asked.single['task'], api.ai.asked.single['target']), ('translate', 'my'));
      await tester.tap(find.text('Use this text'));
      await autosave(tester);
      expect((saves(api).last['data']! as Map)['text'], {
        'titleEn': 'Common room near Test Central',
        'titleMy': 'AI ခေါင်းစဉ်',
        'descriptionMy': 'AI ဖော်ပြချက်',
      });
      expect(find.text('Translate to English'), findsOneWidget);
    });

    testWidgets('an answer that arrives on another step is not lost', (tester) async {
      final api = await openText(tester, _complete, setUp: (api) => api.ai.hold = Completer());
      await tester.tap(find.text('Write with AI'));
      await tester.pump();
      expect(find.text('AI is writing. This can take a minute.'), findsOneWidget);
      await tester.tap(find.widgetWithText(FilledButton, 'Next'));
      await tester.pumpAndSettle();
      api.ai.hold!.complete();
      await tester.pumpAndSettle();
      await tester.tap(find.widgetWithText(TextButton, 'Back'));
      await tester.pumpAndSettle();
      expect(find.text('AI title'), findsOneWidget);
      expect(api.ai.asked, hasLength(1));
    });

    for (final (status, code, message) in [
      (429, 'ai.daily_limit', 'You have used all AI requests for today.'),
      (503, 'ai.budget_used', 'AI help is not available right now.'),
      (422, 'ai.contact_details', 'Your text seems to have a phone number'),
      (422, 'ai.not_enough_answers', 'Answer a few more questions'),
      (502, 'ai.answer_unusable', 'AI could not write a good text this time.'),
    ]) {
      testWidgets('$code is explained and the text stays', (tester) async {
        final api = await openText(tester, _complete, setUp: (api) => api.ai.fail = (status, code));
        await tester.tap(find.text('Make easier to read'));
        await tester.pumpAndSettle();
        expect(find.textContaining(message), findsOneWidget);
        expect(find.text('Common room near Test Central'), findsOneWidget);
        expect(saves(api), isEmpty);
      });
    }

    testWidgets('no requests left: the buttons are off and say why', (tester) async {
      final api = await openText(tester, _complete, setUp: (api) => api.ai.remaining = 0);
      expect(find.text('No AI requests left today'), findsOneWidget);
      await tester.tap(find.text('Write with AI'));
      await tester.pumpAndSettle();
      expect(api.ai.asked, isEmpty);
    });

    testWidgets('unanswered questions are listed without AI and lead to their step', (tester) async {
      await openText(tester, _complete, setUp: (api) => api.ai.available = false);
      expect(find.text('Not answered yet'), findsOneWidget);
      await tester.tap(find.widgetWithText(ListTile, 'Rooms'));
      await tester.pumpAndSettle();
      expect(find.widgetWithText(AppBar, 'Rooms'), findsOneWidget);
    });

    test('an answer of "unknown" or "none" is an answer', () {
      expect(MissingAnswers.of(DraftData(_complete)), [
        'rooms.0.bedType',
        'offer.agentFee.status',
        'offer.visitors',
        'offer.amenityIds',
        'photoIds',
      ]);
      final more = DraftData(_complete)
          .set('rooms.0.bedType', 'none')
          .set('offer.agentFee', {'status': 'unknown'})
          .set('offer.visitors', 'not_allowed')
          .set('offer.amenityIds', [1])
          .set('photoIds', ['x']);
      expect(MissingAnswers.of(more), isEmpty);
    });
  });

  group('Post tab', () {
    testWidgets('signed out it asks to sign in', (tester) async {
      await openPost(tester, signedIn: false, ready: false);
      expect(find.text('Sign in to post a room.'), findsOneWidget);
    });

    testWidgets('without a ready advertiser profile it leads to the profile first', (tester) async {
      final api = await openPost(tester, ready: false);
      expect(find.text('Finish your advertiser profile'), findsOneWidget);
      expect(api.requests.where((r) => r.url.path.startsWith('/listings/v1/drafts')), isEmpty);

      await tester.tap(find.text('Open advertiser profile'));
      await tester.pumpAndSettle();
      expect(find.text('Who is advertising?'), findsWidgets);
    });

    testWidgets('a new ad is created as a draft and opens the wizard at the first step', (tester) async {
      final api = await openPost(tester);
      expect(find.text('No drafts yet'), findsOneWidget);

      await tester.tap(find.text('New ad'));
      await tester.pumpAndSettle();
      expect(api.post.drafts, hasLength(1));
      expect(find.text('Where is it?'), findsOneWidget);
      expect(find.text('Step 1 of 10'), findsWidgets);
    });
  });

  group('wizard', () {
    testWidgets('the postal code finds the address and nearby stations; answers autosave with the version', (
      tester,
    ) async {
      final api = await openPost(tester);
      await tester.tap(find.text('New ad'));
      await tester.pumpAndSettle();

      await tester.enterText(find.byType(TextField).first, '990002');
      await tester.pump();
      await tester.tap(find.text('Find'));
      await tester.pumpAndSettle();
      expect(find.textContaining('Synthetic Avenue'), findsOneWidget);
      expect(find.textContaining('Test Central'), findsOneWidget);
      expect(find.textContaining('NS99'), findsOneWidget);

      // A half-typed unit number is not sent (it would make every autosave fail); the field says how to write it.
      await tester.enterText(find.byType(TextField).last, '#05');
      await autosave(tester);
      expect(find.textContaining('Write it like #05-123'), findsOneWidget);
      expect(saves(api).where((s) => (s['data']! as Map).containsKey('unitNumber')), isEmpty);

      // Key by key, as a person types: what is not saved yet must stay in the field.
      await tester.enterText(find.byType(TextField).last, '');
      for (final typed in ['0', '05', '05-', '05-1', '05-12', '05-123']) {
        tester.testTextInput.enterText(typed);
        await autosave(tester);
        expect(tester.widget<TextField>(find.byType(TextField).last).controller!.text, typed);
      }
      expect(find.textContaining('Write it like #05-123'), findsNothing);
      final saved = saves(api);
      expect(saved, isNotEmpty);
      expect(saved.last['version'], saved.length);
      final data = saved.last['data']! as Map<String, Object?>;
      expect(data['postalCode'], '990002');
      expect(data['unitNumber'], '05-123');
      expect(find.descendant(of: find.byType(SaveIndicator), matching: find.text('Saved')), findsOneWidget);
      // The draft document on the server never holds the unit number (it is encrypted apart).
      expect((api.post.drafts.values.single['data']! as Map).containsKey('unitNumber'), isFalse);

      await next(tester);
      expect(find.text('The home'), findsOneWidget);
      // HDB asks for the flat type and explains what an owner who lives elsewhere needs; other types do not.
      expect(find.text('HDB flat type'), findsNothing);
      await tester.tap(find.text('HDB flat'));
      await tester.pumpAndSettle();
      expect(find.text('HDB flat type'), findsOneWidget);
      expect(find.textContaining('HDB must have approved renting out the whole flat'), findsOneWidget);
      await tester.tap(find.text('Condo'));
      await tester.pumpAndSettle();
      expect(find.text('HDB flat type'), findsNothing);
      await autosave(tester);
      final property = (saves(api).last['data']! as Map)['property']! as Map;
      expect(property['propertyType'], 'condo');
      // Unanswered questions are absent, never false or zero.
      expect(property.containsKey('ownerStaying'), isFalse);
      expect(property.containsKey('otherOccupants'), isFalse);
    });

    testWidgets('a room keeps its card while its details are chosen, and the details are saved', (tester) async {
      final api = await openPost(tester);
      await tester.tap(find.text('New ad'));
      await tester.pumpAndSettle();
      await next(tester);
      await next(tester);
      await tester.tap(find.text('Add room'));
      await tester.pumpAndSettle();
      for (final answer in ['Shared bathroom', 'Queen bed', 'Master room']) {
        await tester.tap(find.text(answer));
        await tester.pumpAndSettle();
        expect(find.text('Room 1'), findsOneWidget);
      }

      await autosave(tester);
      expect((saves(api).last['data']! as Map)['rooms'], [
        {'roomType': 'master', 'bathroomType': 'shared', 'bedType': 'queen'},
      ]);
    });

    testWidgets('a change made on another device is not overwritten: the user reloads', (tester) async {
      final api = await openPost(tester);
      await tester.tap(find.text('New ad'));
      await tester.pumpAndSettle();
      api.post.conflictNextSave = true;
      await tester.enterText(find.byType(TextField).last, '#01-01');
      await autosave(tester);
      expect(find.textContaining('changed on another device'), findsOneWidget);

      await tester.tap(find.text('Load latest'));
      await tester.pumpAndSettle();
      expect(find.textContaining('changed on another device'), findsNothing);
      expect(find.descendant(of: find.byType(SaveIndicator), matching: find.text('Saved')), findsOneWidget);
    });

    testWidgets('photos upload as image bodies; the first is the cover and another can become it', (tester) async {
      final picker = _FakePicker();
      final api = FakeApi();
      api.post.drafts['00000000-0000-7000-8000-00000000aaaa'] = {
        'id': '00000000-0000-7000-8000-00000000aaaa',
        'version': 1,
        'data': {'step': 6},
        'unit': null,
      };
      await openPost(tester, api: api, picker: picker);
      await tester.tap(find.text('Untitled ad'));
      await tester.pumpAndSettle();
      expect(find.text('Photos'), findsOneWidget);

      await tester.tap(find.text('Add photos'));
      await tester.pumpAndSettle();
      expect(api.post.uploadTypes, ['image/png', 'image/png']);
      expect(find.text('Cover photo'), findsOneWidget);
      expect(find.text('2 of 12 photos'), findsOneWidget);
      await autosave(tester);
      final ids = (saves(api).last['data']! as Map)['photoIds']! as List;
      expect(ids, hasLength(2));

      await tester.tap(find.byTooltip('Make cover photo'));
      await autosave(tester);
      expect((saves(api).last['data']! as Map)['photoIds'], [ids[1], ids[0]]);

      await tester.tap(find.byTooltip('Remove photo').first);
      await autosave(tester);
      expect((saves(api).last['data']! as Map)['photoIds'], [ids[0]]);
      expect(api.post.photos.keys, [ids[0]]);
    });

    Future<FakeApi> openPhotos(WidgetTester tester, {required int count, FakeApi? server}) async {
      final api = server ?? FakeApi();
      api.post.drafts['00000000-0000-7000-8000-00000000aaaa'] = {
        'id': '00000000-0000-7000-8000-00000000aaaa',
        'version': 1,
        'data': {'step': 6},
        'unit': null,
      };
      await openPost(tester, api: api, picker: _FakePicker()..count = count);
      await tester.tap(find.text('Untitled ad'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Add photos'));
      await tester.pump();
      await tester.pump();
      return api;
    }

    /// The photos of the draft as last saved, by their place in the picker.
    List<int> order(FakeApi api) => [
      for (final id in (saves(api).last['data']! as Map)['photoIds']! as List) api.post.photos[id]!.last,
    ];

    testWidgets('two photos go up at once and keep the order they were picked in', (tester) async {
      final server = FakeApi();
      server.holdUploads.addAll([for (var i = 0; i < 4; i++) Completer<void>()]);
      final api = await openPhotos(tester, count: 4, server: server);
      int asked() => api.requests.where((r) => r.url.path == '/media/v1/photos').length;
      expect(asked(), 2);
      expect(find.text('0 of 4 photos uploaded'), findsOneWidget);

      // The second overtakes the first, and the fourth the third.
      for (final (i, done) in [(1, 1), (2, 2), (3, 3)]) {
        server.holdUploads[i].complete();
        await tester.pump();
        await tester.pump();
        expect(find.text('$done of 4 photos uploaded'), findsOneWidget);
      }

      expect(asked(), 4);
      server.holdUploads[0].complete();
      await tester.pumpAndSettle();
      expect(find.textContaining('photos uploaded'), findsNothing);
      await autosave(tester);
      expect(order(api), [0, 1, 2, 3]);
    });

    testWidgets('photos that did not arrive can be tried again, also after another step; refused ones cannot', (
      tester,
    ) async {
      final server = FakeApi();
      server.post.failUploads.addAll([(503, 'media.busy'), (422, 'media.invalid'), (500, 'x')]);
      final api = await openPhotos(tester, count: 4, server: server);
      await tester.pumpAndSettle();
      expect(find.text('2 photos were not uploaded.'), findsOneWidget);
      expect(find.text('1 photo could not be added.'), findsOneWidget);
      await autosave(tester);
      expect(order(api), hasLength(1));

      await next(tester);
      await tester.tap(find.widgetWithText(TextButton, 'Back'));
      await tester.pumpAndSettle();
      expect(find.text('2 photos were not uploaded.'), findsOneWidget);
      await tester.tap(find.text('Try again'));
      await tester.pumpAndSettle();
      expect(find.textContaining('not uploaded'), findsNothing);
      await autosave(tester);
      expect(order(api), hasLength(3));
    });

    testWidgets('photos that did not arrive can be left out', (tester) async {
      final server = FakeApi();
      server.post.failUploads.add((500, 'x'));
      final api = await openPhotos(tester, count: 1, server: server);
      await tester.pumpAndSettle();
      await tester.tap(find.text('Leave out'));
      await tester.pumpAndSettle();
      expect(find.textContaining('not uploaded'), findsNothing);
      expect(api.post.photos, isEmpty);
    });

    testWidgets('leaving the ad while photos go up loses none', (tester) async {
      final server = FakeApi();
      server.holdUploads.addAll([Completer<void>(), Completer<void>()]);
      final api = await openPhotos(tester, count: 2, server: server);
      await tester.pageBack();
      await tester.pump();
      await tester.pump(const Duration(seconds: 1));
      for (final hold in server.holdUploads) {
        hold.complete();
      }

      await autosave(tester);
      await autosave(tester);
      expect(order(api), [0, 1]);
    });

    testWidgets('the photo limit comes from the server; without it the usual one is shown', (tester) async {
      Future<void> openPhotos(FakeApi api) async {
        api.post.drafts['00000000-0000-7000-8000-00000000aaaa'] = {
          'id': '00000000-0000-7000-8000-00000000aaaa',
          'version': 1,
          'data': {'step': 6},
          'unit': null,
        };
        await openPost(tester, api: api, picker: _FakePicker());
        await tester.tap(find.text('Untitled ad'));
        await tester.pumpAndSettle();
      }

      await openPhotos(FakeApi()..offlinePaths.add('/listings/v1/limits'));
      expect(find.text('0 of 12 photos'), findsOneWidget);
      await tester.pumpWidget(const SizedBox());

      await openPhotos(FakeApi()..maxPhotos = 1);
      expect(find.text('0 of 1 photos'), findsOneWidget);
      await tester.tap(find.text('Add photos'));
      await tester.pumpAndSettle();
      expect(find.text('1 of 1 photos'), findsOneWidget);
      expect(tester.widget<FilledButton>(find.widgetWithText(FilledButton, 'Add photos')).onPressed, isNull);
      await autosave(tester);
    });

    testWidgets('the photo rows do not overlap', (tester) async {
      await openPost(tester, picker: _FakePicker()..count = 3);
      await tester.tap(find.text('New ad'));
      await tester.pumpAndSettle();
      for (var i = 0; i < 6; i++) {
        await next(tester);
      }

      await tester.tap(find.text('Add photos'));
      await tester.pumpAndSettle();
      final thumbnails = [for (var i = 0; i < 3; i++) tester.getRect(find.byType(PhotoThumbnail).at(i))];
      expect(thumbnails[1].top - thumbnails[0].bottom, greaterThanOrEqualTo(8));
      expect(thumbnails[2].top - thumbnails[1].bottom, greaterThanOrEqualTo(8));
      await autosave(tester);
    });

    testWidgets('the check lists what is missing and leads back to that step', (tester) async {
      final api = FakeApi();
      api.post.drafts['00000000-0000-7000-8000-00000000bbbb'] = {
        'id': '00000000-0000-7000-8000-00000000bbbb',
        'version': 1,
        'data': {'postalCode': '990002', 'step': 8},
        'unit': null,
      };
      await openPost(tester, api: api);
      await tester.tap(find.text('Untitled ad'));
      await tester.pumpAndSettle();
      await next(tester);

      expect(find.text('Check and publish'), findsOneWidget);
      expect(find.text('Still needed before publishing'), findsOneWidget);
      final publish = tester.widget<FilledButton>(find.widgetWithText(FilledButton, 'Publish'));
      expect(publish.onPressed, isNull);

      // Each line names the question. The rooms of the offer are not listed while there are no rooms.
      for (final question in ['Type of home', 'What are you renting out?', 'Monthly rent', 'What the rent covers']) {
        expect(find.text(question), findsOneWidget);
      }
      expect(find.text('Which rooms?'), findsNothing);

      await tester.tap(find.text('Monthly rent'));
      await tester.pumpAndSettle();
      expect(find.text('Rent and costs'), findsWidgets);
      // What is open on this page says so, until it is answered; then one tap leads back to the check.
      expect(find.text('Please answer this.'), findsNWidgets(3));
      await tester.enterText(find.byType(TextField).first, '850');
      await tester.pump();
      expect(find.text('Please answer this.'), findsNWidgets(2));
      await tester.tap(find.widgetWithText(FilledButton, 'Check again'));
      await tester.pumpAndSettle();
      expect(find.text('Check and publish'), findsOneWidget);
      expect(find.text('Monthly rent'), findsNothing);
      expect(find.text('What the rent covers'), findsOneWidget);
    });

    /// Opens a saved draft at [step].
    Future<FakeApi> openAt(WidgetTester tester, int step, Map<String, Object?> data) async {
      final api = FakeApi();
      api.post.drafts['00000000-0000-7000-8000-00000000dddd'] = {
        'id': '00000000-0000-7000-8000-00000000dddd',
        'version': 1,
        'data': {...data, 'step': step},
        'unit': null,
      };
      await openPost(tester, api: api);
      await tester.tap(_firstDraft);
      await tester.pumpAndSettle();
      return api;
    }

    testWidgets('a number out of range is explained and does not stop the other answers from being saved', (
      tester,
    ) async {
      final api = await openAt(tester, 3, {
        'offer': {
          'arrangement': 'whole_room',
          'deposit': {'status': 'required'},
        },
      });
      expect(find.text('Required'), findsWidgets);
      final months = find.byType(TextField).at(1);
      await tester.tap(months);
      for (final typed in ['5', '50', '500']) {
        tester.testTextInput.enterText(typed);
        await autosave(tester);
        expect(tester.widget<TextField>(months).controller!.text, typed);
      }
      expect(find.textContaining('This is months of rent, not dollars.'), findsOneWidget);

      await tester.enterText(find.byType(TextField).first, '850.50');
      await autosave(tester);
      final offer = (saves(api).last['data']! as Map)['offer']! as Map;
      expect(offer['priceAmount'], 850.5);
      expect(offer['deposit'], {'status': 'required'});
    });

    testWidgets('an answer the server refuses is named, not everything after it', (tester) async {
      final api = await openAt(tester, 8, {..._complete});
      api.post.refuse = ['data.offer.priceAmount'];
      await next(tester);
      expect(find.text('This answer could not be saved. Please change it.'), findsOneWidget);
      expect(find.text('Rent and costs · Monthly rent'), findsOneWidget);
      expect(tester.widget<FilledButton>(find.widgetWithText(FilledButton, 'Publish')).onPressed, isNull);

      await tester.tap(find.text('Rent and costs · Monthly rent'));
      await tester.pumpAndSettle();
      expect(find.text('Please check this answer.'), findsOneWidget);
      api.post.refuse = [];
      await tester.tap(find.widgetWithText(FilledButton, 'Check again'));
      await tester.pumpAndSettle();
      expect(find.widgetWithText(FilledButton, 'Send for review'), findsOneWidget);
    });

    testWidgets('for gender: Male, Female or Both, one at a time, and a second tap takes it back', (tester) async {
      final api = await openAt(tester, 4, {..._complete});
      Object? saved() => ((saves(api).last['data']! as Map)['offer']! as Map)['forGender'];
      Future<void> tap(String choice) async {
        final chip = find.widgetWithText(ChoiceChip, choice);
        await tester.ensureVisible(chip);
        await tester.pumpAndSettle();
        await tester.tap(chip);
        await tester.pumpAndSettle();
        await autosave(tester);
      }

      List<String> chosen() => [
        for (final chip in ['Male', 'Female', 'Both'])
          if (tester.widget<ChoiceChip>(find.widgetWithText(ChoiceChip, chip)).selected) chip,
      ];

      expect(chosen(), isEmpty);
      for (final (choice, value) in [('Male', 'male'), ('Both', 'both'), ('Female', 'female')]) {
        await tap(choice);
        expect(saved(), value);
        expect(chosen(), [choice]);
      }
      await tap('Female');
      expect(saved(), isNull);
      expect(chosen(), isEmpty);
    });

    for (final (step, field, choices) in [
      (1, 'floor', {'Low': 'low', 'Middle': 'middle', 'High': 'high'}),
      (4, 'couples', {'Welcome': 'yes', 'Not possible': 'no'}),
      (4, 'aircon', {'Any time': 'any_time', 'Certain hours only': 'limited_hours'}),
    ]) {
      testWidgets('$field: optional, one answer at a time, and a second tap takes it back', (tester) async {
        final api = await openAt(tester, step, {..._complete});
        Object? saved() => ((saves(api).last['data']! as Map)['offer']! as Map)[field];
        Future<void> tap(String choice) async {
          final chip = find.widgetWithText(ChoiceChip, choice);
          await tester.ensureVisible(chip);
          await tester.pumpAndSettle();
          await tester.tap(chip);
          await tester.pumpAndSettle();
          await autosave(tester);
        }

        for (final MapEntry(key: choice, value: value) in choices.entries) {
          await tap(choice);
          expect(saved(), value);
        }
        await tap(choices.keys.last);
        expect(saved(), isNull);
      });
    }

    testWidgets('the chat is always offered; other contacts are added to it', (tester) async {
      final api = await openAt(tester, 8, {..._complete}..remove('contactChannels'));
      expect(find.text('Chat in the app: always on'), findsOneWidget);
      expect(find.widgetWithText(FilterChip, 'Chat in the app'), findsNothing);
      expect(find.text('Required'), findsNothing);
      await tester.tap(find.widgetWithText(FilterChip, 'WhatsApp'));
      await autosave(tester);
      expect((saves(api).last['data']! as Map)['contactChannels'], ['in_app_chat', 'whatsapp']);
      await tester.tap(find.widgetWithText(FilterChip, 'WhatsApp'));
      await autosave(tester);
      expect((saves(api).last['data']! as Map)['contactChannels'], ['in_app_chat']);
    });

    testWidgets('answers another answer makes necessary are listed at once', (tester) async {
      await openAt(tester, 8, {
        'postalCode': '990002',
        'property': {'propertyType': 'hdb'},
        'offer': {
          'deposit': {'status': 'required'},
          'agentFee': {'status': 'required'},
        },
      });
      await next(tester);
      for (final question in [
        'Does the owner live there?',
        'Deposit in months of rent',
        'Agent fee amount',
        'Lease length in months',
      ]) {
        expect(find.text(question), findsOneWidget);
      }
    });

    testWidgets('after removing a room the offer covers the one that is left', (tester) async {
      final api = await openAt(tester, 2, {
        'rooms': [
          {'roomType': 'common'},
          {'roomType': 'master'},
        ],
        'offer': {
          'arrangement': 'whole_room',
          'roomIndexes': [1],
        },
      });
      await tester.tap(find.byTooltip('Remove room').first);
      await autosave(tester);
      expect(((saves(api).last['data']! as Map)['offer']! as Map)['roomIndexes'], [0]);
    });

    testWidgets('a title is cut where the server cuts it', (tester) async {
      final api = await openAt(tester, 7, const {});
      // Three UTF-16 units in one visible character.
      await tester.enterText(find.byType(TextField).first, 'မို' * 60);
      await autosave(tester);
      final title = ((saves(api).last['data']! as Map)['text']! as Map)['titleMy']! as String;
      expect(title.length, 120);
      expect(find.text('120/120'), findsOneWidget);
    });

    testWidgets('a complete first ad is sent for review and the result says why', (tester) async {
      final api = FakeApi();
      api.post.drafts['00000000-0000-7000-8000-00000000cccc'] = {
        'id': '00000000-0000-7000-8000-00000000cccc',
        'version': 1,
        'data': {..._complete, 'step': 8},
        'unit': '#05-123',
      };
      await openPost(tester, api: api);
      await tester.tap(find.text('Common room near Test Central'));
      await tester.pumpAndSettle();
      await next(tester);

      expect(find.text('A moderator checks this ad before it is shown.'), findsOneWidget);
      expect(find.text('It is your first ad.'), findsOneWidget);
      // Compliance notes are not reasons to hold an ad and are not shown as such.
      expect(find.textContaining('occupancy'), findsNothing);

      await tester.tap(find.widgetWithText(FilledButton, 'Send for review'));
      await tester.pumpAndSettle();
      final publish = api.requests.lastWhere((r) => r.url.path.endsWith('/publish'));
      // Moving to the preview saved the step, so the draft is at version 2.
      expect(jsonDecode(publish.body), {'version': 2});
      expect(find.text('Waiting for review'), findsOneWidget);
      expect(find.textContaining('It is your first ad.'), findsOneWidget);
      expect(api.post.drafts, isEmpty);

      await tester.tap(find.text('Back to my ads'));
      await tester.pumpAndSettle();
      expect(find.text('My ads'), findsWidgets);
      expect(find.text('Common room near Test Central'), findsOneWidget);
      expect(find.text('Waiting for review'), findsOneWidget);
    });

    testWidgets('a publish whose earlier answer was lost leads to My ads instead of an error (K-106)', (tester) async {
      final api = FakeApi();
      api.post.drafts['00000000-0000-7000-8000-00000000dddd'] = {
        'id': '00000000-0000-7000-8000-00000000dddd',
        'version': 1,
        'data': {..._complete, 'step': 8},
        'unit': null,
      };
      api.post.draftGoneOnPublish = true;
      api.post.ads.add('00000000-0000-7000-8000-00000000eeee', state: 'pending_review');
      await openPost(tester, api: api);
      await tester.tap(find.text('Common room near Test Central'));
      await tester.pumpAndSettle();
      await next(tester);

      await tester.tap(find.widgetWithText(FilledButton, 'Send for review'));
      await tester.pumpAndSettle();
      expect(find.text('We could not confirm the publish. Check My ads: the ad may already be there.'), findsOneWidget);
      expect(find.text('My ads'), findsWidgets);
      expect(find.text('Waiting for review'), findsOneWidget);
    });

    testWidgets('the template writes both languages and never the address or unit number', (tester) async {
      final api = FakeApi();
      api.post.drafts['00000000-0000-7000-8000-00000000dddd'] = {
        'id': '00000000-0000-7000-8000-00000000dddd',
        'version': 1,
        'data': {..._complete, 'text': <String, Object?>{}, 'step': 7},
        'unit': '#05-123',
      };
      await openPost(tester, api: api);
      await tester.tap(find.text('Untitled ad'));
      await tester.pumpAndSettle();
      expect(find.text('Title and description'), findsOneWidget);

      await tester.tap(find.text('Write it for me'));
      await autosave(tester);
      final text = (saves(api).last['data']! as Map)['text']! as Map;
      expect(text['titleEn'], 'Common room near Test Central');
      expect(text['titleMy'], isNotNull);
      expect(text['descriptionMy'], contains(RegExp('[\u1000-\u109F]')));
      for (final value in text.values) {
        expect(value, isNot(contains('990002')));
        expect(value, isNot(contains('05-123')));
        expect(value, isNot(contains('Synthetic Avenue')));
      }
    });

    testWidgets('the template writes a title from the room while the kind of offer is open', (tester) async {
      final api = FakeApi();
      final data = DraftData({..._complete, 'text': <String, Object?>{}, 'step': 7}).set('offer.arrangement', null);
      api.post.drafts['00000000-0000-7000-8000-00000000dddd'] = {
        'id': '00000000-0000-7000-8000-00000000dddd',
        'version': 1,
        'data': data.toJson(),
      };
      await openPost(tester, api: api);
      await tester.tap(find.text('Untitled ad'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Write it for me'));
      await autosave(tester);
      final text = (saves(api).last['data']! as Map)['text']! as Map;
      expect(text['titleEn'], 'Common room near Test Central');
      expect(text['titleMy'], contains('Test Central'));
      expect(find.text('Common room near Test Central', skipOffstage: false), findsOneWidget);
    });

    testWidgets('without answers for a title the template says so and keeps the own title', (tester) async {
      final api = FakeApi();
      final data = DraftData({
        ..._complete,
        'text': {'titleEn': 'My own title'},
        'step': 7,
      }).set('offer.arrangement', null).set('rooms', null);
      api.post.drafts['00000000-0000-7000-8000-00000000dddd'] = {
        'id': '00000000-0000-7000-8000-00000000dddd',
        'version': 1,
        'data': data.toJson(),
      };
      await openPost(tester, api: api);
      await tester.tap(find.text('My own title'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Write it for me'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Replace'));
      await tester.pump();
      expect(find.text('Answer a few more questions about the room first.'), findsOneWidget);
      await autosave(tester);
      final text = (saves(api).last['data']! as Map)['text']! as Map;
      expect(text['titleEn'], 'My own title');
      expect(text['descriptionEn'], isNotNull);
    });
  });

  group('draft data', () {
    test('setting a path adds nested answers, and clearing removes them with empty parents', () {
      final data = DraftData().set('offer.deposit.status', 'required').set('offer.deposit.months', 1.5);
      expect(data.toJson(), {
        'offer': {
          'deposit': {'status': 'required', 'months': 1.5},
        },
      });
      expect(data['offer.deposit.months'], 1.5);
      final cleared = data.set('offer.deposit.status', null).set('offer.deposit.months', '  ');
      expect(cleared.toJson(), isEmpty);
      expect(
        DraftData({
          'rooms': [
            {'roomType': 'common'},
          ],
        })['rooms.0.roomType'],
        'common',
      );
      expect(DraftData()['rooms.3.roomType'], isNull);
    });

    test('setting an answer of one room keeps the list, the other rooms and the other answers', () {
      final data = DraftData().set('rooms', [
        {'roomType': 'common'},
        {'roomType': 'master'},
      ]);
      final edited = data.set('rooms.0.bathroomType', 'shared').set('rooms.1.maxOccupancy', 2);
      expect(edited.toJson(), {
        'rooms': [
          {'roomType': 'common', 'bathroomType': 'shared'},
          {'roomType': 'master', 'maxOccupancy': 2},
        ],
      });

      // Clearing a room's last answer leaves the room, so the rooms after it keep their position.
      final cleared = data.set('rooms.0.roomType', null);
      expect(cleared.rooms, [
        <String, Object?>{},
        {'roomType': 'master'},
      ]);
      expect(data.set('rooms.5.roomType', 'studio'), data); // no such room
    });

    test('the template says nothing it does not know', () async {
      final en = await stringsFor(const Locale('en'));
      final empty = DescriptionTemplate.write(en, DraftData());
      expect(empty.title, isEmpty);
      expect(empty.description, isEmpty);

      final some = DescriptionTemplate.write(
        en,
        DraftData({
          'offer': {'arrangement': 'bed_space', 'priceAmount': 400},
        }),
      );
      expect(some.title, 'Bed space');
      expect(some.description, 'Rent: S\$400 / month');
    });

    test('a room title has no flat type next to a station, a whole home keeps it', () async {
      final en = await stringsFor(const Locale('en'));
      String title(String arrangement, {String? station}) => DescriptionTemplate.write(
        en,
        DraftData({
          'property': {'propertyType': 'hdb', 'flatType': 'five_room'},
          'offer': {'arrangement': arrangement},
        }),
        nearestStation: station,
      ).title;

      expect(title('shared_room', station: 'Test Central'), 'Shared room near Test Central');
      expect(title('entire_property', station: 'Test Central'), contains('5-room flat near Test Central'));
      expect(title('shared_room'), 'Shared room in 5-room flat');
    });

    test('male only or female only is said in the title and the text, both only in the text', () async {
      final en = await stringsFor(const Locale('en'));
      DraftText write(String? gender, {String arrangement = 'whole_room'}) => DescriptionTemplate.write(
        en,
        DraftData({
          'rooms': [
            {'roomType': 'common'},
          ],
          'offer': {
            'arrangement': arrangement,
            'roomIndexes': [0],
            'forGender': ?gender,
          },
        }),
        nearestStation: 'Serangoon',
      );

      expect(write('male').title, 'Looking for a male roommate in Common room near Serangoon');
      expect(write('female').title, 'Looking for a female roommate in Common room near Serangoon');
      expect(write('female').description, contains('For gender: Female'));
      expect(write('both').title, 'Common room near Serangoon');
      expect(write('both').description, contains('For gender: Both'));
      for (final open in [null, 'unknown']) {
        expect(write(open).title, 'Common room near Serangoon');
        expect(write(open).description, isNot(contains('gender')));
      }
      expect(write('male', arrangement: 'entire_property').title, isNot(contains('roommate')));

      final my = await stringsFor(const Locale('my'));
      expect(my.templateTitleForMale('X'), allOf(contains('X'), contains(my.genderMale)));
      expect(my.templateTitleForFemale('X'), allOf(contains('X'), contains(my.genderFemale)));
    });

    test('says couples, air-con and floor in the description only when answered', () async {
      final en = await stringsFor(const Locale('en'));
      String write(Map<String, Object?> offer) =>
          DescriptionTemplate.write(en, DraftData({'offer': offer})).description;

      final said = write({'couples': 'yes', 'aircon': 'limited_hours', 'floor': 'high'});
      expect(
        said,
        allOf(contains('Couples are welcome.'), contains('Air-con: Certain hours only'), contains('Floor: High')),
      );
      expect(write({'couples': 'no'}), isEmpty);
      expect(write({'couples': 'unknown', 'aircon': 'unknown', 'floor': 'unknown'}), isEmpty);
    });

    test('Myanmar strings are used for the Myanmar text', () async {
      final my = await stringsFor(const Locale('my'));
      final text = DescriptionTemplate.write(my, DraftData(_complete), nearestStation: 'Test Central');
      expect(text.title, contains('Test Central'));
      expect(text.description, contains(RegExp('[\u1000-\u109F]')));
      expect(my, isA<AppLocalizations>());
    });
  });
}
