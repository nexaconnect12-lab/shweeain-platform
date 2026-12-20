/// Incoming Android App Links and iOS universal links (FR-SHR-01, ADR-0017). Built and tested, but switched off: the
/// app declares no links until the domain and the signing details exist (K-84, T-39), so nothing calls this yet.
///
/// Only `https` links to the configured website host are accepted, and only the listing page in either language,
/// `/<my|en>/listings/<uuid>`. Anything else returns null and is never shown or logged.
abstract final class AppLinks {
  static final _uuid = RegExp(r'^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$');

  /// Whether the app handles links at all. Changing this needs the platform files and owner approval (T-39).
  static const enabled = false;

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
