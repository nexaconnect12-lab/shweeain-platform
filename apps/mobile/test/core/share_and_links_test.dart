import 'package:flutter_test/flutter_test.dart';
import 'package:shweeain_mobile/core/routing/app_links.dart';
import 'package:shweeain_mobile/core/share/share_links.dart';

/// Shared links and the (switched-off) app-link parser (FR-SHR-01, T-39; Phase 17).
void main() {
  const id = '0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b';
  final site = Uri.parse('https://www.example/');

  group('share links', () {
    test('point at the website listing page in the reader\'s language', () {
      final links = ShareLinks(webBaseUrl: site);
      expect(links.listing(id, 'my').toString(), 'https://www.example/my/listings/$id');
      expect(links.listing(id, 'en').toString(), 'https://www.example/en/listings/$id');
      expect(links.listing(id, 'fr').toString(), 'https://www.example/en/listings/$id');
    });

    test('are absent when the website is not set up', () {
      expect(const ShareLinks().listing(id, 'en'), isNull);
    });
  });

  group('app links', () {
    test('stay switched off', () => expect(AppLinks.enabled, isFalse));

    test('accept only https listing pages on the website host', () {
      expect(AppLinks.listingId(Uri.parse('https://www.example/my/listings/$id'), site), id);
      expect(AppLinks.listingId(Uri.parse('https://WWW.EXAMPLE/en/listings/${id.toUpperCase()}'), site), id);
    });

    test('refuse everything else', () {
      for (final link in [
        'http://www.example/en/listings/$id',
        'https://evil.example/en/listings/$id',
        'https://www.example.evil/en/listings/$id',
        'https://user@www.example/en/listings/$id',
        'https://www.example:8443/en/listings/$id',
        'https://www.example/en/listings/$id#x',
        'https://www.example/fr/listings/$id',
        'https://www.example/en/listings/not-a-uuid',
        'https://www.example/en/listings/$id/edit',
        'https://www.example/en/mrt/bishan',
      ]) {
        expect(AppLinks.listingId(Uri.parse(link), site), isNull, reason: link);
      }

      expect(AppLinks.listingId(Uri.parse('https://www.example/en/listings/$id'), null), isNull);
    });
  });
}
