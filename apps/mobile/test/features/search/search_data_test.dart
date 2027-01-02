import 'dart:convert';
import 'dart:io';

import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:shweeain_mobile/core/api/api_client.dart';
import 'package:shweeain_mobile/core/api/api_config.dart';
import 'package:shweeain_mobile/core/widgets/price_label.dart';
import 'package:shweeain_mobile/features/saved/data/saved_models.dart';
import 'package:shweeain_mobile/features/search/data/search_filter.dart';
import 'package:shweeain_mobile/features/search/data/search_models.dart';
import 'package:shweeain_mobile/features/search/data/search_repository.dart';
import 'package:shweeain_mobile/features/search/ui/search_labels.dart';
import 'package:shweeain_mobile/features/wanted/data/wanted_models.dart';
import 'package:shweeain_mobile/l10n/generated/app_localizations_en.dart';

import '../../helpers/fake_api.dart';

ApiClient _client(http.Client inner, {Uri? base}) =>
    ApiClient(inner, config: ApiConfig(apiBaseUrl: base ?? Uri.parse('https://api.test/')));

Future<ApiFailure?> _failureFor(int status, {String? code, String body = ''}) async {
  final client = _client(
    MockClient((_) async => http.Response(body.isEmpty ? jsonEncode({'code': ?code}) : body, status)),
  );
  try {
    await client.getJson('/x');
    return null;
  } on ApiException catch (e) {
    return e.failure;
  }
}

void main() {
  group('Money (K-64: exact amounts)', () {
    test('reads the API string form into whole cents', () {
      expect(Money.parse('850.00', 'SGD'), const Money(85000, 'SGD'));
      expect(Money.parse('899.5', 'SGD'), const Money(89950, 'SGD'));
      expect(Money.parse('900', 'SGD'), const Money(90000, 'SGD'));
    });

    test('reads JSON numbers only when they are exact to the cent', () {
      expect(Money.parse(850, 'SGD'), const Money(85000, 'SGD'));
      expect(Money.parse(850.5, 'SGD'), const Money(85050, 'SGD'));
      expect(Money.parse(0.125, 'SGD'), isNull);
    });

    test('refuses anything it cannot read exactly', () {
      for (final value in ['', '1e3', '-5', '12.345', 'abc', ' 850']) {
        expect(Money.parse(value, 'SGD'), isNull, reason: value);
      }
      expect(Money.parse(-5, 'SGD'), isNull);
      expect(Money.parse('850.00', null), isNull);
      expect(Money.parse(null, 'SGD'), isNull);
    });
  });

  group('search results', () {
    test('a full result is read with its station and line colours', () {
      final item = SearchResultItem.fromJson(syntheticItem(1))!;
      expect(item.listingId, listingId(1));
      expect(item.price, const Money(80100, 'SGD'));
      expect(item.basis, PriceBasis.perRoom);
      expect(item.title.resolve('my'), 'ဆင်သက်တစ် အခန်း 1');
      expect(item.availableFrom, DateTime(2027, 1, 15));
      expect(item.nearestStation!.codes, ['SH1', 'SG4']);
      expect(item.nearestStation!.colours.first!.toARGB32(), 0xFFD42E12);
      expect(item.nearestStation!.distanceM, 450);
    });

    test('a result with an unknown basis, period or price is skipped, never guessed', () {
      Map<String, Object?> price(Map<String, Object?> changes) => syntheticItem(
        1,
        changes: {
          'price': {'amount': '800.00', 'currency': 'SGD', 'basis': 'per_room', 'period': 'monthly', ...changes},
        },
      );
      expect(SearchResultItem.fromJson(price({'basis': 'per_week'})), isNull);
      expect(SearchResultItem.fromJson(price({'period': 'weekly'})), isNull);
      expect(SearchResultItem.fromJson(price({'amount': 'n/a'})), isNull);
      expect(SearchResultItem.fromJson(syntheticItem(1, changes: {'listingId': null})), isNull);
      expect(SearchResultItem.fromJson('not a map'), isNull);
    });

    test('missing values read as unknown, never as no or zero', () {
      final item = SearchResultItem.fromJson(
        syntheticItem(
          1,
          changes: {
            'houseRules': <String, Object?>{},
            'utilities': null,
            'occupancy': {'max': null, 'current': null, 'availableSpaces': null},
            'nearestStation': null,
            'contactVerified': null,
          },
        ),
      )!;
      expect(item.cooking, 'unknown');
      expect(item.utilities, 'unknown');
      expect(item.availableSpaces, isNull);
      expect(item.nearestStation, isNull);
      expect(item.contactVerified, isFalse);
    });

    test('a result with a field of the wrong type is skipped, not a failed page', () {
      expect(
        SearchResultItem.fromJson(
          syntheticItem(
            1,
            changes: {
              'occupancy': {'max': 2, 'current': 1, 'availableSpaces': 'two'},
            },
          ),
        ),
        isNull,
      );
      expect(SearchResultItem.fromJson(syntheticItem(1, changes: {'photoCount': null}))!.photoCount, isNull);
      expect(SearchResultItem.fromJson(syntheticItem(1))!.photoIds, isEmpty); // an older server
    });

    test('a line colour that is not #RRGGBB is left uncoloured', () {
      expect(parseLineColour('#D42E12')!.toARGB32(), 0xFFD42E12);
      expect(parseLineColour('red'), isNull);
      expect(parseLineColour('#FFF'), isNull);
      expect(parseLineColour(null), isNull);
    });
  });

  group('labels', () {
    final l10n = AppLocalizationsEn();

    test('one month is singular; more months plural (found on the emulator: "1 months of rent")', () {
      expect(SearchLabels.deposit(l10n, 'required', null, months: 1), '1 month of rent');
      expect(SearchLabels.deposit(l10n, 'required', null, months: 1.5), '1.5 months of rent');
      expect(SearchLabels.lease(l10n, 1, null), 'At least 1 month');
      expect(SearchLabels.lease(l10n, 3, null), 'At least 3 months');
      expect(SearchLabels.lease(l10n, null, 1), 'Up to 1 month');
      expect(SearchLabels.lease(l10n, 6, 12), '6 to 12 months');
    });
  });

  group('listing detail', () {
    test('reads money sent as JSON numbers by the detail API', () {
      final detail = ListingDetail.fromJson(syntheticDetail(2))!;
      expect(detail.price, const Money(80200, 'SGD'));
      expect(detail.deposit, const Money(80000, 'SGD'));
      expect(detail.utilities, const Money(6000, 'SGD'));
      expect(detail.street, 'Synthetic Avenue 1');
      expect(detail.visitors, 'unknown');
      expect(detail.photoIds, isEmpty);
    });

    test('says whom the room is for only when the ad does', () {
      expect(ListingDetail.fromJson(syntheticDetail(2))!.forGender, 'unknown');
      final said = ListingDetail.fromJson(
        syntheticDetail(
          2,
          changes: {
            'houseRules': {'forGender': 'female'},
          },
        ),
      )!;
      expect(said.forGender, 'female');
    });

    test('says couples, air-con and floor only when the ad does (an older server sends none of them)', () {
      final old = ListingDetail.fromJson(syntheticDetail(2))!;
      expect((old.couples, old.aircon, old.floor), ('unknown', 'unknown', 'unknown'));
      final said = ListingDetail.fromJson(
        syntheticDetail(
          2,
          changes: {
            'floorLevel': 'high',
            'houseRules': {'couples': 'yes', 'aircon': 'limited_hours'},
          },
        ),
      )!;
      expect((said.couples, said.aircon, said.floor), ('yes', 'limited_hours', 'high'));
    });

    test('has the number, the latest posting and the views, or nothing where the server says nothing', () {
      final detail = ListingDetail.fromJson(syntheticDetail(2, changes: {'repostedAt': '2026-12-10T00:00:00Z'}))!;
      expect((detail.number, detail.postedAt, detail.views), (100002, DateTime.utc(2026, 12, 10), 25));

      final old = ListingDetail.fromJson(
        syntheticDetail(2, changes: {'number': null, 'publishedAt': null, 'views': null}),
      )!;
      expect((old.number, old.postedAt, old.views), (null, null, null));
    });

    test('keeps the photo order and drops photo IDs it cannot trust (Phase 13)', () {
      final detail = ListingDetail.fromJson(
        syntheticDetail(
          2,
          changes: {
            'photos': [
              {'id': '00000000-0000-7000-8000-000000000002', 'urls': <String, Object?>{}},
              {'id': '../../profile/v1/me'},
              {'id': '00000000-0000-7000-8000-000000000001'},
              'not a photo',
            ],
          },
        ),
      )!;
      expect(detail.photoIds, ['00000000-0000-7000-8000-000000000002', '00000000-0000-7000-8000-000000000001']);
    });

    test('a detail with an unknown basis is refused', () {
      expect(
        ListingDetail.fromJson(
          syntheticDetail(
            2,
            changes: {
              'price': {'amount': 900, 'currency': 'SGD', 'basis': 'per_week', 'period': 'monthly'},
            },
          ),
        ),
        isNull,
      );
    });
  });

  group('SearchFilter v1 JSON', () {
    test('an empty filter sends only the version, market and order', () {
      expect(const SearchFilter().toJson(country: 'SG'), {'filterVersion': 1, 'country': 'SG', 'sort': 'best_match'});
    });

    test('every chosen filter is sent with the API names, lists in a stable order', () {
      final filter = SearchFilter(
        stations: {
          const SelectedStation(id: 245, nameEn: 'B', nameMy: null),
          const SelectedStation(id: 101, nameEn: 'A', nameMy: null),
        },
        lines: {'SHL'},
        maxDistanceM: 800,
        priceBasis: PriceBasis.perPerson,
        priceMin: 500,
        priceMax: 900,
        maxDeposit: 1000,
        noAgentFee: true,
        roomTypes: {'master', 'common'},
        arrangements: {'shared_room'},
        propertyTypes: {'hdb'},
        cooking: {'light'},
        bathrooms: {'attached'},
        furnishing: {'partial', 'full'},
        beds: {'queen'},
        smoking: {'not_allowed'},
        visitors: {'allowed'},
        pets: {'restricted', 'allowed'},
        advertiserTypes: {'owner'},
        groupSize: 2,
        maxSharing: 3,
        ownerStaying: 'no',
        forGender: 'female',
        couplesWelcome: true,
        contactVerified: true,
        hasPhotos: true,
        amenities: {7, 3},
        moveIn: DateTime(2027, 2, 3),
        keywords: 'condo pool',
        sort: 'price_asc',
      );
      expect(filter.toJson(country: 'SG'), {
        'filterVersion': 1,
        'country': 'SG',
        'location': {
          'stations': [101, 245],
          'lines': ['SHL'],
          'maxDistanceM': 800,
        },
        'keywords': 'condo pool',
        'price': {'basis': 'per_person', 'min': 500, 'max': 900},
        'maxDeposit': 1000,
        'noAgentFee': true,
        'roomTypes': ['common', 'master'],
        'arrangements': ['shared_room'],
        'propertyTypes': ['hdb'],
        'cooking': ['light'],
        'bathroomTypes': ['attached'],
        'furnishing': ['full', 'partial'],
        'bedTypes': ['queen'],
        'smoking': ['not_allowed'],
        'visitors': ['allowed'],
        'pets': ['allowed', 'restricted'],
        'advertiserTypes': ['owner'],
        'groupSize': 2,
        'maxSharing': 3,
        'ownerStaying': 'no',
        'forGender': 'female',
        'couplesWelcome': true,
        'contactVerified': true,
        'hasPhotos': true,
        'requiredAmenities': [3, 7],
        'availability': {'moveIn': '2027-02-03'},
        'sort': 'price_asc',
      });
      expect(filter.activeFilterCount, 24);

      // A saved search comes back with every filter it was saved with (orders and names are not stored).
      expect(savedFilterFromJson(filter.toJson(country: 'SG')), filter.copyWith(sort: 'best_match'));
      expect(filter.copyWith().hashCode, filter.hashCode);
      expect(filter.clearedFilters().activeFilterCount, 0);
    });

    test('a location always sends its distance (1 km unless chosen); a basis without amounts sends the basis', () {
      final json = SearchFilter(
        stations: {const SelectedStation(id: 1, nameEn: 'A', nameMy: null)},
        priceBasis: PriceBasis.perBed,
      ).toJson(country: 'SG');
      expect(json['location'], {
        'stations': [1],
        'maxDistanceM': 1000,
      });
      expect(json['price'], {'basis': 'per_bed'});
    });

    test('search words are trimmed, without control characters; blank text is no filter', () {
      expect(SearchFilter.words('  condo\u0000pool\n'), 'condo pool');
      expect(SearchFilter.words(' \t '), isNull);
      expect(SearchFilter.words('ကလီမန်တီ '), 'ကလီမန်တီ');
      expect(const SearchFilter().toJson(country: 'SG').containsKey('keywords'), isFalse);
    });

    test('nearest MRT without a station falls back to the default order', () {
      expect(const SearchFilter(sort: 'nearest_mrt').toJson(country: 'SG')['sort'], 'best_match');
    });

    test('price order without a price basis falls back to the default order (the server refuses it)', () {
      expect(const SearchFilter(sort: 'price_asc').effectiveSort, 'best_match');
      expect(const SearchFilter(sort: 'price_desc', priceBasis: PriceBasis.perRoom).effectiveSort, 'price_desc');
      expect(
        const SearchFilter(sort: 'price_asc', noAgentFee: true).clearedFilters().toJson(country: 'SG')['sort'],
        'best_match',
      );
    });

    test('every filter the app can build passes the server rules', () {
      final full = SearchFilter(
        stations: {
          for (var i = 1; i <= SearchOptions.maxStations; i++) SelectedStation(id: i, nameEn: '$i', nameMy: null),
        },
        lines: {for (var i = 0; i < SearchOptions.maxLines; i++) 'L${String.fromCharCode(65 + i)}'},
        maxDistanceM: SearchOptions.anyDistance,
        near: const SelectedPoint(code: '560123', latitude: 1.301, longitude: 103.812),
        nearM: SearchOptions.pointDistances.last,
        priceBasis: PriceBasis.perRoom,
        priceMin: 1,
        priceMax: 2,
        maxDeposit: 3,
        noAgentFee: true,
        roomTypes: SearchOptions.roomTypes.toSet(),
        arrangements: SearchOptions.arrangements.toSet(),
        propertyTypes: SearchOptions.propertyTypes.toSet(),
        cooking: SearchOptions.cooking.toSet(),
        bathrooms: SearchOptions.bathrooms.toSet(),
        furnishing: SearchOptions.furnishing.toSet(),
        beds: SearchOptions.beds.toSet(),
        smoking: SearchOptions.houseRules.toSet(),
        visitors: SearchOptions.houseRules.toSet(),
        pets: SearchOptions.houseRules.toSet(),
        advertiserTypes: SearchOptions.advertiserTypes.toSet(),
        groupSize: SearchOptions.maxPeople,
        maxSharing: 1,
        ownerStaying: 'yes',
        forGender: SearchOptions.genders.last,
        couplesWelcome: true,
        contactVerified: true,
        hasPhotos: true,
        moveIn: DateTime(2027),
        sort: 'price_desc',
      );
      for (final sort in SearchOptions.sorts) {
        for (final filter in [const SearchFilter(), full]) {
          final json = filter.copyWith(sort: sort).toJson(country: 'SG');
          expect(validateSearch(json, {'pageSize': '20'}), isEmpty, reason: '$sort $json');
        }
      }
    });

    test('the distance choices and limits match the Search.Api settings (contract, K-65)', () {
      final settings = jsonDecode(
        File('../../src/Services/Search/ShweEain.Search.Api/appsettings.json').readAsStringSync(),
      );
      final location = (settings['Search'] as Map)['Location'] as Map;
      expect(location['DistanceOptionsMeters'], [...SearchOptions.distances, SearchOptions.anyDistance]);
      expect(location['MaxStationDistanceMeters'], SearchOptions.anyDistance);
      expect(location['DefaultStationDistanceMeters'], SearchOptions.defaultDistance);
      expect(SearchOptions.pointDistances, contains(SearchOptions.defaultPointDistance));
      expect(SearchOptions.pointDistances.last, lessThanOrEqualTo(location['MaxPointRadiusMeters'] as int));
      expect(location['MaxStations'], SearchOptions.maxStations);
      expect(location['MaxLines'], SearchOptions.maxLines);
      expect(location['MaxAreas'], SearchOptions.maxAreas);
      expect((settings['Search'] as Map)['MaxRequiredAmenities'], SearchOptions.maxAmenities);
      expect((settings['Search'] as Map)['MaxKeywordLength'], SearchOptions.maxKeywordLength);
    });

    test('the choices are exactly the values the server accepts (contract)', () {
      final source = File('../../src/Services/Search/ShweEain.Search.Application/SearchValues.cs').readAsStringSync();
      Set<String> server(String name) {
        final values = RegExp('$name = Set\\(([^)]*)\\)').firstMatch(source)!.group(1)!;
        return {for (final m in RegExp('"([a-z_]+)"').allMatches(values)) m.group(1)!};
      }

      expect(SearchOptions.roomTypes.toSet(), server('RoomTypes'));
      expect(SearchOptions.arrangements.toSet(), server('Arrangements'));
      expect(SearchOptions.propertyTypes.toSet(), server('PropertyTypes'));
      expect(SearchOptions.cooking.toSet(), server('CookingPolicies'));
      expect(SearchOptions.bathrooms.toSet(), server('BathroomTypes'));
      expect(SearchOptions.furnishing.toSet(), server('Furnishings'));
      expect(SearchOptions.beds.toSet(), server('BedTypes'));
      expect(SearchOptions.houseRules.toSet(), server('HouseRulePolicies'));
      expect(SearchOptions.yesNo.toSet(), server('YesNo'));
      expect(SearchOptions.genders.toSet(), server('SearcherGenders'));
      expect(SearchOptions.advertiserTypes.toSet(), server('AdvertiserTypes'));

      final rules = File('../../src/Services/Search/ShweEain.Search.Application/SearchFilterValidator.cs')
          .readAsStringSync();
      expect(rules, contains('Range(filter.GroupSize, 1, ${SearchOptions.maxPeople}, "groupSize")'));
      expect(rules, contains('Range(filter.MaxSharing, 1, ${SearchOptions.maxPeople}, "maxSharing")'));
    });

    test('a room request searches with its group size (from 2 people) and sharing limit', () {
      SearchFilter search(int people, int? sharing) => WantedCriteria(
        budgetMax: 900,
        basis: PriceBasis.perPerson,
        groupSize: people,
        maxSharing: sharing,
        moveIn: DateTime(2027),
      ).toSearchFilter();
      expect((search(1, null).groupSize, search(1, null).maxSharing), (null, null));
      expect((search(3, 4).groupSize, search(3, 4).maxSharing), (3, 4));
    });

    test('a postal code sends its point and distance, nearest first, and reads back from a saved search', () {
      const point = SelectedPoint(code: '560123', latitude: 1.301, longitude: 103.812);
      final filter = const SearchFilter().withPoint(point, 3000);
      final json = filter.toJson(country: 'SG');
      expect(json['location'], {
        'point': {'lat': 1.301, 'lng': 103.812, 'radiusM': 3000, 'postalCode': '560123'},
      });
      expect(json['sort'], 'nearest_point');
      final saved = savedFilterFromJson(jsonDecode(jsonEncode(json)))!;
      expect((saved.near, saved.nearM, saved.effectiveSort), (point, 3000, 'nearest_point'));

      // Another order stays; without the postal code the default order is used.
      expect(const SearchFilter(sort: 'latest').withPoint(point, null).effectiveSort, 'latest');
      final without = filter.withPoint(null, null);
      expect((without.nearM, without.effectiveSort, without.hasLocation), (null, 'best_match', false));
      expect(const SearchFilter().withPoint(point, null).nearDistanceM, SearchOptions.defaultPointDistance);
    });

    test('areas alone are a location without a distance or a nearest-station order', () {
      const area = SelectedArea(id: 4, nameEn: 'Harbour Town', nameMy: null);
      final filter = SearchFilter(areas: {area}, sort: 'nearest_mrt');
      final json = filter.toJson(country: 'SG');
      expect(json['location'], {
        'areas': [4],
      });
      expect(json['sort'], 'best_match');
      expect(filter.copyWith(noAgentFee: true).clearedFilters().areas, {area});
      expect(savedFilterFromJson(json), filter.copyWith(sort: 'best_match'));
    });

    test('clearing filters keeps the location and the order', () {
      const station = SelectedStation(id: 1, nameEn: 'A', nameMy: null);
      final filter = SearchFilter(stations: {station}, noAgentFee: true, roomTypes: {'master'}, sort: 'latest');
      expect(filter.clearedFilters(), SearchFilter(stations: {station}, sort: 'latest'));
    });
  });

  group('API address (D-03)', () {
    test('only absolute https addresses, or http outside release builds', () {
      expect(ApiConfig.parse('https://api.example', allowHttp: false).toString(), 'https://api.example/');
      expect(ApiConfig.parse('http://10.0.2.2:5110', allowHttp: true).toString(), 'http://10.0.2.2:5110/');
      expect(ApiConfig.parse('http://10.0.2.2:5110', allowHttp: false), isNull);
      for (final bad in [
        '',
        'api.example',
        'ftp://api.example',
        'https://u:p@api.example',
        'https://api.example?x=1',
      ]) {
        expect(ApiConfig.parse(bad, allowHttp: true), isNull, reason: bad);
      }
    });

    test('without an address no request is made', () async {
      var calls = 0;
      final client = ApiClient(
        MockClient((_) async {
          calls++;
          return http.Response('{}', 200);
        }),
        config: const ApiConfig(),
      );
      await expectLater(
        client.getJson('/x'),
        throwsA(isA<ApiException>().having((e) => e.failure, 'failure', ApiFailure.notConfigured)),
      );
      expect(calls, 0);
    });
  });

  group('API failures', () {
    test('statuses and problem codes map to what the screens show', () async {
      expect(await _failureFor(400), ApiFailure.invalid);
      expect(await _failureFor(404), ApiFailure.notFound);
      expect(await _failureFor(409, code: 'search.stale_cursor'), ApiFailure.staleCursor);
      expect(await _failureFor(409, code: 'listing.something_else'), ApiFailure.conflict);
      expect(await _failureFor(401), ApiFailure.unauthorized);
      expect(await _failureFor(403), ApiFailure.forbidden);
      expect(await _failureFor(503, body: '{"code": "profile.verification_unavailable"}'), ApiFailure.unavailable);
      expect(await _failureFor(410), ApiFailure.gone);
      expect(await _failureFor(413), ApiFailure.invalid);
      expect(await _failureFor(429), ApiFailure.rateLimited);
      expect(await _failureFor(503, body: '<html>busy</html>'), ApiFailure.server);
      expect(await _failureFor(200, body: 'not json'), ApiFailure.server);
    });

    test('a response larger than the limit is refused while reading', () async {
      final client = ApiClient(
        MockClient((_) async => http.Response(jsonEncode({'items': List.filled(200, 'x' * 50)}), 200)),
        config: ApiConfig(apiBaseUrl: Uri.parse('https://api.test/')),
        maxResponseBytes: 1024,
      );
      await expectLater(
        client.getJson('/x'),
        throwsA(isA<ApiException>().having((e) => e.failure, 'failure', ApiFailure.server)),
      );
    });

    test('socket and TLS errors are "offline"; anything else is a server failure', () async {
      final socket = _client(MockClient((_) async => throw const SocketException('reset')));
      await expectLater(
        socket.getJson('/x'),
        throwsA(isA<ApiException>().having((e) => e.failure, 'failure', ApiFailure.offline)),
      );
      final tls = _client(MockClient((_) async => throw const HandshakeException('bad certificate')));
      await expectLater(
        tls.getJson('/x'),
        throwsA(isA<ApiException>().having((e) => e.failure, 'failure', ApiFailure.offline)),
      );
      final other = _client(MockClient((_) async => throw const FormatException('odd')));
      await expectLater(
        other.getJson('/x'),
        throwsA(isA<ApiException>().having((e) => e.failure, 'failure', ApiFailure.server)),
      );
    });

    test('no connection is "offline"', () async {
      final client = _client(MockClient((request) async => throw http.ClientException('down', request.url)));
      await expectLater(
        client.getJson('/x'),
        throwsA(isA<ApiException>().having((e) => e.failure, 'failure', ApiFailure.offline)),
      );
    });

    test('a slow server is a timeout', () async {
      final client = ApiClient(
        MockClient((_) => Future.delayed(const Duration(milliseconds: 50), () => http.Response('{}', 200))),
        config: ApiConfig(apiBaseUrl: Uri.parse('https://api.test/')),
        timeout: const Duration(milliseconds: 5),
      );
      await expectLater(
        client.getJson('/x'),
        throwsA(isA<ApiException>().having((e) => e.failure, 'failure', ApiFailure.timeout)),
      );
    });

    test('the language goes in Accept-Language and the base path is kept', () async {
      late http.Request seen;
      final client = _client(
        MockClient((request) async {
          seen = request;
          return http.Response('{}', 200);
        }),
        base: Uri.parse('https://api.test/gateway'),
      );
      await client.getJson('/search/v1/transit/lines', language: 'my');
      expect(seen.url.toString(), 'https://api.test/gateway/search/v1/transit/lines');
      expect(seen.headers['Accept-Language'], startsWith('my'));
    });
  });

  group('repository', () {
    HttpSearchRepository repository(FakeApi api) =>
        HttpSearchRepository(_client(api.client), country: 'SG', pageSize: 20);

    test('results that cannot be read are skipped and counted; the rest are shown', () async {
      final api = FakeApi(
        listings: [
          syntheticItem(1),
          syntheticItem(
            2,
            changes: {
              'price': {'amount': '900.00', 'currency': 'SGD', 'basis': 'per_week', 'period': 'monthly'},
            },
          ),
          syntheticItem(3),
        ],
      );
      final page = await repository(api).search(const SearchFilter());
      expect(page.items.map((i) => i.listingId), [listingId(1), listingId(3)]);
      expect(page.skipped, 1);
      expect(api.requests.single.url.queryParameters, {'pageSize': '20'});
      expect(api.requests.single.headers['Content-Type'], startsWith('application/json'));
    });

    test('the cursor is passed on unchanged', () async {
      final api = FakeApi(listings: [for (var i = 0; i < 25; i++) syntheticItem(i)]);
      final first = await repository(api).search(const SearchFilter());
      final second = await repository(api).search(const SearchFilter(), cursor: first.nextCursor);
      expect(first.items, hasLength(20));
      expect(second.items, hasLength(5));
      expect(second.nextCursor, isNull);
      expect(api.requests.last.url.queryParameters['cursor'], '20');
    });

    test('a listing ID that is not a UUID never reaches the URL', () async {
      final api = FakeApi();
      for (final id in ['../profile/v1/me', '-' * 36, '0000000000000000000000000000000000-0']) {
        await expectLater(
          repository(api).listing(id),
          throwsA(isA<ApiException>().having((e) => e.failure, 'failure', ApiFailure.notFound)),
          reason: id,
        );
      }
      expect(api.requests, isEmpty);
    });

    test('a response of the wrong shape is a server failure, not a crash', () async {
      final api = FakeApi(count: null);
      final client = _client(MockClient((_) async => http.Response(jsonEncode({'count': 'many'}), 200)));
      await expectLater(
        HttpSearchRepository(client, country: 'SG', pageSize: 20).count(const SearchFilter()),
        throwsA(isA<ApiException>().having((e) => e.failure, 'failure', ApiFailure.server)),
      );
      expect(api.requests, isEmpty);
    });
  });

  test('stations of a line stand in the order of their numbers, branches last, the hub first', () {
    StationSuggestion station(int id, List<(String, String)> lines) => StationSuggestion(
      stationId: id,
      name: LocalizedText.fromJson({'en': 'S$id', 'my': null}),
      lines: [for (final (line, code) in lines) StationLine(lineCode: line, stationCode: code, colour: null)],
      interchange: lines.length > 1,
    );
    final byLine = stationsByLine([
      station(1, [('EWL', 'CG1')]),
      station(2, [('EWL', 'EW10')]),
      station(3, [('EWL', 'EW9'), ('SKL', 'SW1')]),
      station(4, [('EWL', 'EW1')]),
      station(5, [('SKL', 'STC')]),
    ]);
    expect([for (final s in byLine['EWL']!) s.stationId], [4, 3, 2, 1]);
    expect([for (final s in byLine['SKL']!) s.stationId], [5, 3]);
  });
}
