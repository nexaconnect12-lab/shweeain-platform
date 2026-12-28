/// Incoming Android App Links (FR-SHR-01, ADR-0017; link_opener.dart). iOS universal links come with the iPhone part.
///
/// Only `https` links to the configured website host are accepted, and only the listing page in either language,
/// `/<my|en>/listings/<uuid>`. Anything else returns null and is never shown or logged.
abstract final class AppLinks {
  static final _uuid = RegExp(r'^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$');

  /// The listing ID a link opens, or null.
  static String? listingId(Uri link, Uri? website) {
    if (website == null ||
        link.scheme != 'https' ||
        website.scheme != 'https' ||
        link.host.toLowerCase() != website.host.toLowerCase() ||
        (link.hasPort && link.port != 443) ||
        link.userInfo.isNotEmpty ||
        link.hasFragment) {
      return null;
    }

    final segments = link.pathSegments.where((s) => s.isNotEmpty).toList();
    if (segments.length != 3 || !(segments[0] == 'my' || segments[0] == 'en') || segments[1] != 'listings') {
      return null;
    }

    return _uuid.hasMatch(segments[2]) ? segments[2].toLowerCase() : null;
  }
}
