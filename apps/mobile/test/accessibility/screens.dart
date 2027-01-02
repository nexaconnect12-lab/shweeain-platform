import 'package:shweeain_mobile/core/routing/app_routes.dart';

import '../helpers/fake_api.dart';

const _ad = '00000000-0000-7000-8000-0000000000a1';
const _oldAd = '00000000-0000-7000-8000-0000000000a2';
const _removedAd = '00000000-0000-7000-8000-0000000000a3';
const _removedRequest = '00000000-0000-7000-8000-0000000000b3';
const _request = '00000000-0000-7000-8000-0000000000b1';
const _myRequest = '00000000-0000-7000-8000-0000000000b2';
const _contact = '00000000-0000-7000-8000-0000000000c1';
const _wizardSteps = [
  'location',
  'property',
  'rooms',
  'offer',
  'move-in',
  'amenities',
  'photos',
  'text',
  'contact',
  'preview',
];

String _draft(int step) => '00000000-0000-7000-8000-0000000000d$step';

/// Every screen of the app with its address. A new screen belongs here too: the accessibility tests open all of them.
Map<String, String> screens(FakeApi api) => {
  'home': AppRoutes.search,
  'results': AppRoutes.results,
  'results map': AppRoutes.resultsMap,
  'listing': AppRoutes.listing(listingId(1)),
  'listing not found': AppRoutes.listing(listingId(9)),
  'filters': AppRoutes.searchFilters,
  'place': AppRoutes.place,
  'inbox': AppRoutes.inbox,
  'requests': AppRoutes.wanted,
  'request': AppRoutes.wantedAd(_request),
  'saved': AppRoutes.saved,
  'post': AppRoutes.post,
  for (final (i, name) in _wizardSteps.indexed) 'wizard $name': AppRoutes.draft(_draft(i)),
  'published': AppRoutes.published,
  'my ads': AppRoutes.myAds,
  'my ad': AppRoutes.myAd(_ad),
  'removed ad': AppRoutes.myAd(_removedAd),
  'edit ad': AppRoutes.editAd(_ad),
  'matching requests': AppRoutes.matchingRequests(_ad),
  'my requests': AppRoutes.myWanted,
  'my request': AppRoutes.myWantedAd(_myRequest),
  'removed request': AppRoutes.myWantedAd(_removedRequest),
  'new request': AppRoutes.newWanted,
  'edit request': AppRoutes.editWanted(_myRequest),
  'messages': AppRoutes.messages,
  'conversation': AppRoutes.conversation(api.messaging.conversations.first['id']! as String),
  'new message': AppRoutes.newMessage('listing', listingId(1)),
  'account': AppRoutes.account,
  'advertiser': AppRoutes.advertiser,
  'advertiser type': AppRoutes.advertiserType,
  'declarations': AppRoutes.advertiserDeclarations,
  'add contact': AppRoutes.advertiserAddContact,
  'verify contact': AppRoutes.advertiserVerifyContact(_contact),
  'notification settings': AppRoutes.notificationSettings,
  'blocked people': AppRoutes.blockedPeople,
  'account data': AppRoutes.accountData,
  'terms': AppRoutes.terms,
  'not found': '/no-such-page',
};

/// A synthetic account with something on every screen.
FakeApi filledApi() {
  final api = FakeApi(
    listings: [for (var i = 1; i <= 3; i++) syntheticItem(i)],
    details: {listingId(1): syntheticDetail(1)},
  );
  api.profile
    ..advertiserType = 'owner'
    ..acceptedVersion = 1
    ..contacts.add({
      'id': _contact,
      'channel': 'phone',
      'value': '+65 8000 0000',
      'verified': false,
      'verifiedAt': null,
      'codeExpiresAt': null,
    });
  api.profile
    ..addBlock(1)
    ..addBlock(2, kind: 'wanted_request', role: 'owner', titleEn: null)
    ..addBlock(3, kind: null);
  api.post.ads
    ..add(_ad, title: 'Live room', expiresSoon: true, views: 7, answerBy: '2026-12-27T02:00:00Z')
    ..add(_oldAd, state: 'expired', title: 'Old room')
    ..add(_removedAd, state: 'removed', title: 'Removed room');
  api.appeals
    ..removed(_removedAd)
    ..removed(_removedRequest, canAppeal: false, status: 'open');
  for (final (i, _) in _wizardSteps.indexed) {
    api.post.drafts[_draft(i)] = {
      'id': _draft(i),
      'version': 1,
      'data': {...?(api.post.ads.listings[_ad]!['data'] as Map<String, Object?>?), 'step': i},
      'unit': null,
    };
  }

  api.ai.available = true;
  api.wanted
    ..add(id: _request, amenities: [3, 7])
    ..add(
      id: _myRequest,
      mine: true,
      amenities: [3, 9],
      areas: [
        {
          'id': 4,
          'name': {'en': 'Harbour Town', 'my': null},
        },
      ],
    )
    ..add(id: _removedRequest, mine: true, state: 'archived')
    ..ads[_removedRequest]!['removedAt'] = '2026-12-20T02:00:00Z'
    ..matches[_ad] = [_request];
  api.messaging.addConversation(texts: ['Hello', 'Hi'], mine: [true, false], unread: 1, otherReadSeq: 1);
  api.alerts
    ..savedIds.add(listingId(1))
    ..cards[listingId(1)] = syntheticItem(1)
    ..addInbox('expiry_reminder', {'listingId': _ad, 'expiresAt': '2026-12-20T00:00:00Z'}, read: true)
    ..addInbox('wanted_match', {'requestId': _request, 'listingId': _ad});
  return api;
}
