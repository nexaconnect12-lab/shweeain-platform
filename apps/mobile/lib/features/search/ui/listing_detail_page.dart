import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api/api_client.dart';
import '../../../core/api/api_error_view.dart';
import '../../../core/auth/auth_controller.dart';
import '../../../core/design/large_text.dart';
import '../../../core/design/tokens.dart';
import '../../../core/format/age.dart';
import '../../../core/format/formatters.dart';
import '../../../core/share/share_links.dart';
import '../../../core/share/share_sheet.dart';
import '../../../core/share/sharer.dart';
import '../../../core/share/web_page.dart';
import '../../../core/share/whatsapp.dart';
import '../../../core/widgets/distance_label.dart';
import '../../../core/widgets/empty_state.dart';
import '../../../core/widgets/fact_row.dart';
import '../../../core/widgets/key_facts.dart';
import '../../../core/widgets/listing_photo.dart';
import '../../../core/widgets/loading.dart';
import '../../../core/widgets/long_text.dart';
import '../../../core/widgets/page_scaffold.dart';
import '../../../core/widgets/photo_viewer.dart';
import '../../../core/widgets/price_label.dart';
import '../../../core/widgets/station_code.dart';
import '../../../core/widgets/verification_badge.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../../amenities/amenity_widgets.dart';
import '../../messages/data/messaging_repository.dart';
import '../../messages/ui/contact_sheet.dart';
import '../../my_ads/data/my_ads_repository.dart';
import '../../reports/data/report_repository.dart';
import '../../reports/ui/report_sheet.dart';
import '../../saved/ui/saved_page.dart';
import '../data/search_filter.dart';
import '../data/search_models.dart';
import '../state/search_state.dart';
import 'place_map.dart';
import 'search_labels.dart';
import 'search_page.dart';
import 'search_widgets.dart';

/// A public listing. Unknown values read "Not stated". Contact needs sign-in and messaging (Phases 12 and 17).
class ListingDetailPage extends ConsumerStatefulWidget {
  const ListingDetailPage({super.key, required this.id, this.item});

  final String id;

  /// What the results showed of it: stands there until the rest has arrived. Null when opened from a link, a
  /// notification or a conversation.
  final SearchResultItem? item;

  @override
  ConsumerState<ListingDetailPage> createState() => _ListingDetailPageState();
}

class _ListingDetailPageState extends ConsumerState<ListingDetailPage> {
  /// Keeps the photo a person swiped to while the rest of the page arrives.
  final _photos = GlobalKey();

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final id = widget.id;
    final item = widget.item;
    final detail = ref.watch(listingDetailProvider(id));
    // The detail API has no station data; search has. Without an answer the page simply does not name one.
    final card = item ?? ref.watch(listingCardProvider(id)).value;
    return switch (detail) {
      AsyncData(:final value) => _Detail(listing: value, card: card, photosKey: _photos),
      AsyncLoading() when item != null => _Preview(item: item, photosKey: _photos),
      AsyncError(isLoading: true) when item != null => _Preview(item: item, photosKey: _photos),
      // Without internet what the results showed is better than nothing.
      AsyncError(:final error) when item != null && _noConnection(error) => _Preview(
        item: item,
        photosKey: _photos,
        below: ApiErrorView(error: error, onRetry: () => ref.invalidate(listingDetailProvider(id))),
      ),
      AsyncError(:final error) => PageScaffold(
        appBar: AppBar(
          actions: [ReportHiddenAdButton(error: error, subject: ReportSubject.listing, subjectId: id)],
        ),
        body: switch (ApiErrorView.failureOf(error)) {
          ApiFailure.gone => _Unavailable(title: l10n.detailGoneTitle, message: l10n.detailGoneMessage),
          ApiFailure.notFound => _Unavailable(title: l10n.detailNotFoundTitle, message: l10n.detailNotFoundMessage),
          _ => ApiErrorView(error: error, onRetry: () => ref.invalidate(listingDetailProvider(id))),
        },
      ),
      _ => PageScaffold(appBar: AppBar(), body: const Loading()),
    };
  }
}

bool _noConnection(Object error) =>
    const {ApiFailure.offline, ApiFailure.timeout}.contains(ApiErrorView.failureOf(error));

class _Unavailable extends StatelessWidget {
  const _Unavailable({required this.title, required this.message});

  final String title;
  final String message;

  @override
  Widget build(BuildContext context) => EmptyState(
    icon: Icons.home_outlined,
    title: title,
    message: message,
    action: OutlinedButton(
      onPressed: () => Navigator.of(context).maybePop(),
      child: Text(AppLocalizations.of(context).detailBack),
    ),
  );
}

/// The top of the page with what the results already know, looking as it will when everything is there.
class _Preview extends StatelessWidget {
  const _Preview({required this.item, required this.photosKey, this.below = const Loading()});

  final SearchResultItem item;

  /// In place of the rest of the page.
  final Widget below;
  final GlobalKey photosKey;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final title = item.title.resolve(Localizations.localeOf(context).languageCode) ?? l10n.detailUntitled;
    final photos = item.photoIds.isEmpty ? [?item.coverPhotoId] : item.photoIds;
    return PageScaffold(
      appBar: AppBar(title: Text(title, maxLines: 1, overflow: TextOverflow.ellipsis)),
      body: ListView(
        padding: _pagePadding,
        children: [
          ..._top(context, photos: photos, price: item.price, basis: item.basis, title: title, photosKey: photosKey),
          ..._place(item),
          Padding(padding: const EdgeInsets.all(Space.xl), child: below),
        ],
      ),
    );
  }
}

/// The nearest station and the map. Without positions (an older server) the station can be seen in the browser.
List<Widget> _place(SearchResultItem? card) => [
  if (card?.nearestStation case final station?) _Nearest(station),
  if (card case SearchResultItem(:final area, nearestStation: final station)
      when area != null || station?.location != null)
    PlaceMap(area: area, station: station),
];

const _pagePadding = EdgeInsets.fromLTRB(Space.l, Space.s, Space.l, Space.xl);

List<Widget> _top(
  BuildContext context, {
  required List<String> photos,
  required Money price,
  required PriceBasis basis,
  required String title,
  required GlobalKey photosKey,
}) => [
  if (photos.isNotEmpty)
    _Photos(key: photosKey, ids: photos)
  else
    // Lower than photos are: there is nothing to look at.
    ClipRRect(
      borderRadius: BorderRadius.circular(12),
      child: const AspectRatio(aspectRatio: 2, child: NoPhoto()),
    ),
  const SizedBox(height: Space.m),
  PriceLabel(amount: price.amount, basis: basis, currency: price.currency, prominent: true),
  const SizedBox(height: Space.s),
  Semantics(header: true, child: Text(title, style: Theme.of(context).textTheme.titleLarge)),
];

class _Nearest extends ConsumerWidget {
  const _Nearest(this.station);

  final NearestStation station;

  /// The station, never the home: an ad does not say where that is. By name, because the server sends no position.
  static Uri mapOf(NearestStation station, String name) => Uri.https('www.google.com', '/maps/search/', {
    'api': '1',
    'query': [name, 'MRT Station', if (station.codes.isNotEmpty) '(${station.codes.join('/')})', 'Singapore'].join(' '),
  });

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final name = station.name.resolve(Localizations.localeOf(context).languageCode);
    if (name == null) {
      return const SizedBox.shrink();
    }

    return Padding(
      padding: const EdgeInsets.only(top: Space.m),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Wrap(
            spacing: Space.xs,
            runSpacing: Space.xs,
            crossAxisAlignment: WrapCrossAlignment.center,
            children: [
              for (var i = 0; i < station.codes.length; i++)
                StationCode(code: station.codes[i], colour: i < station.colours.length ? station.colours[i] : null),
              Text(l10n.nearestStation(name), style: Theme.of(context).textTheme.bodyMedium),
            ],
          ),
          Wrap(
            spacing: Space.m,
            crossAxisAlignment: WrapCrossAlignment.center,
            children: [
              DistanceLabel(meters: station.distanceM),
              if (station.location == null)
                TextButton.icon(
                  onPressed: () =>
                      openPageOrShowAddress(context, ref, mapOf(station, station.name.resolve('en') ?? name)),
                  icon: const Icon(Icons.map_outlined),
                  label: Text(l10n.stationOnMap),
                ),
            ],
          ),
        ],
      ),
    );
  }
}

/// Rooms near the same station at a similar price, for somebody whom this one does not suit. Nothing at all when
/// there are none or the search fails.
class _SimilarRooms extends ConsumerWidget {
  const _SimilarRooms({required this.listing, required this.station});

  final ListingDetail listing;
  final NearestStation station;

  /// A quarter less to a quarter more, in the same way of paying; for women or men only when this one is.
  SearchFilter get _filter => SearchFilter(
    stations: {SelectedStation(id: station.stationId, nameEn: station.name.en, nameMy: station.name.my)},
    priceBasis: listing.basis,
    priceMin: (listing.price.amount * 0.75).floor(),
    priceMax: (listing.price.amount * 1.25).ceil(),
    forGender: const {'male', 'female'}.contains(listing.forGender) ? listing.forGender : null,
  );

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final filter = _filter;
    final rooms = ref.watch(similarRoomsProvider((id: listing.id, filter: filter))).value ?? const [];
    final name = station.name.resolve(Localizations.localeOf(context).languageCode);
    if (rooms.isEmpty || name == null) {
      return const SizedBox.shrink();
    }

    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        _Section(l10n.similarRoomsTitle),
        for (final item in rooms)
          Padding(
            padding: const EdgeInsets.only(bottom: Space.m),
            child: ResultCard(item: item),
          ),
        OutlinedButton(
          onPressed: () => openResults(context, ref, filter),
          child: _ButtonText(l10n.similarRoomsMore(name)),
        ),
      ],
    );
  }
}

class _Detail extends ConsumerWidget {
  const _Detail({required this.listing, required this.card, required this.photosKey});

  final ListingDetail listing;

  /// What search knows of it: the nearest station and the area.
  final SearchResultItem? card;
  final GlobalKey photosKey;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final language = Localizations.localeOf(context).languageCode;
    final localeName = Localizations.localeOf(context).toLanguageTag();
    final title = listing.title.resolve(language) ?? l10n.detailUntitled;
    final description = listing.description.resolve(language);
    final about = [
      if (listing.postedAt case final posted?)
        withAge(l10n, l10n.detailPosted(Formatters.date(posted.toLocal(), localeName)), posted),
      if (listing.number case final number?) l10n.adNumber('$number'),
      if (listing.views case final views?) l10n.detailViews('$views'),
    ].join(' · ');
    // The facts of an only room stand in the panel on top; several rooms each have their own below.
    final single = listing.rooms.length == 1 ? listing.rooms.single : null;
    // With large text a bar with both buttons would cover the page (K-146), so they stand below the price instead.
    final large = isLargeText(context);
    final share = Builder(
      builder: (button) => OutlinedButton.icon(
        onPressed: () => _share(button, ref, title),
        icon: const Icon(Icons.share_outlined),
        label: _ButtonText(l10n.detailShare),
      ),
    );
    // Only contacts that are really shown; an older server does not say which these are.
    final channels = switch (listing.advertiser?.contacts) {
      final kinds? => [if (listing.contactChannels.contains('in_app_chat')) 'in_app_chat', ...kinds],
      null => listing.contactChannels,
    };
    final whatsApp = listing.advertiser?.contacts?.contains('whatsapp') ?? false;
    void openContact() => showContactSheet(context, listingId: listing.id, title: title, channels: channels);
    final contact = FilledButton.icon(
      onPressed: openContact,
      icon: const Icon(Icons.chat_bubble_outline),
      // Beside the WhatsApp button there is only room for a short word.
      label: _ButtonText(whatsApp && !large ? l10n.wantedMessage : l10n.detailContact),
    );
    final whatsAppButton = _WhatsAppButton(listing: listing, title: title, signedOut: openContact);

    return PageScaffold(
      appBar: AppBar(
        title: Text(title, maxLines: 1, overflow: TextOverflow.ellipsis),
        actions: [
          SaveRoomButton(listingId: listing.id),
          // The detail does not say whose listing it is: anyone may open the sheet (signed out, it asks to sign in);
          // the server refuses one's own listing (`report.own_content`).
          IconButton(
            tooltip: l10n.reportAction,
            icon: const Icon(Icons.flag_outlined),
            onPressed: () => showReportSheet(context, subject: ReportSubject.listing, subjectId: listing.id),
          ),
        ],
      ),
      body: ListView(
        padding: _pagePadding,
        children: [
          ..._top(
            context,
            photos: listing.photoIds,
            price: listing.price,
            basis: listing.basis,
            title: title,
            photosKey: photosKey,
          ),
          if (about.isNotEmpty) ...[
            const SizedBox(height: Space.xs),
            Text(about, style: theme.textTheme.bodySmall?.copyWith(color: theme.colorScheme.onSurfaceVariant)),
          ],
          if (large) ...[
            const SizedBox(height: Space.m),
            SizedBox(width: double.infinity, child: contact),
            if (whatsApp) ...[const SizedBox(height: Space.s), SizedBox(width: double.infinity, child: whatsAppButton)],
            const SizedBox(height: Space.s),
            SizedBox(width: double.infinity, child: share),
          ],
          ..._place(card),
          const SizedBox(height: Space.l),
          KeyFacts(
            facts: [
              if (single != null) ...[
                (
                  icon: Icons.bed_outlined,
                  label: l10n.factRoomType,
                  value: SearchLabels.roomType(l10n, single.roomType),
                ),
                (
                  icon: Icons.bathtub_outlined,
                  label: l10n.factBathroom,
                  value: SearchLabels.bathroom(l10n, single.bathroomType),
                ),
              ],
              (
                icon: Icons.vpn_key_outlined,
                label: l10n.filterArrangement,
                value: SearchLabels.arrangement(l10n, listing.arrangement),
              ),
              (
                icon: Icons.group_outlined,
                label: l10n.factOccupancy,
                value: listing.currentOccupants == null || listing.maxOccupancy == null
                    ? null
                    : l10n.occupancyValue(listing.currentOccupants!, listing.maxOccupancy!),
              ),
              (
                icon: Icons.event_outlined,
                label: l10n.factAvailableFrom,
                value: Formatters.isNow(listing.availableFrom)
                    ? l10n.availableNow
                    : Formatters.date(listing.availableFrom, localeName),
              ),
              (
                icon: Icons.date_range_outlined,
                label: l10n.factLease,
                value: SearchLabels.lease(l10n, listing.minLeaseMonths, listing.maxLeaseMonths),
              ),
            ],
          ),
          if (listing.advertiser case final advertiser?) ...[
            const SizedBox(height: Space.m),
            FactRow(label: l10n.detailAdvertiser, value: SearchLabels.advertiserType(l10n, advertiser.type)),
            if (advertiser.ceaNumber case final cea?)
              Text(l10n.ceaNumberDeclared(cea), style: theme.textTheme.bodySmall),
            if (advertiser.contactVerified) ...[
              const SizedBox(height: Space.xs),
              const Align(
                alignment: AlignmentDirectional.centerStart,
                child: VerificationBadge(kind: VerificationKind.contact),
              ),
              const SizedBox(height: Space.xs),
              Text(l10n.badgeContactVerifiedNote, style: theme.textTheme.bodySmall),
            ],
          ],
          _Section(l10n.detailAbout),
          if (description == null)
            Text(
              l10n.detailNoDescription,
              style: theme.textTheme.bodyMedium?.copyWith(color: theme.colorScheme.onSurfaceVariant),
            )
          else
            LongText(description),
          _Section(l10n.detailCosts),
          FactRow(
            label: l10n.factDeposit,
            value: SearchLabels.deposit(l10n, listing.depositStatus, listing.deposit, months: listing.depositMonths),
          ),
          FactRow(
            label: l10n.factAgentFee,
            value: SearchLabels.agentFee(l10n, listing.agentFeeStatus, listing.agentFee),
          ),
          FactRow(
            label: l10n.factUtilities,
            value: SearchLabels.utilities(l10n, listing.utilitiesStatus, listing.utilities),
          ),
          _Section(l10n.detailPlace),
          FactRow(label: l10n.filterPropertyType, value: SearchLabels.propertyType(l10n, listing.propertyType)),
          if (listing.flatType != 'not_applicable')
            FactRow(label: l10n.factFlatType, value: SearchLabels.flatType(l10n, listing.flatType)),
          FactRow(
            label: l10n.factFloorArea,
            value: listing.floorAreaSqm == null ? null : l10n.floorAreaValue(Formatters.decimal(listing.floorAreaSqm!)),
          ),
          if (SearchLabels.floor(l10n, listing.floor) case final floor?) FactRow(label: l10n.floorLabel, value: floor),
          FactRow(label: l10n.factOwnerStaying, value: SearchLabels.yesNo(l10n, listing.ownerStaying)),
          FactRow(label: l10n.factSpaces, value: listing.availableSpaces?.toString()),
          if (listing.rooms.isNotEmpty) _Section(l10n.detailRooms),
          for (final (index, room) in listing.rooms.indexed) ...[
            if (listing.rooms.length > 1)
              Padding(
                padding: const EdgeInsets.only(top: Space.s),
                child: Text(l10n.detailRoomNumber(index + 1), style: theme.textTheme.titleSmall),
              ),
            if (single == null) ...[
              FactRow(label: l10n.factRoomType, value: SearchLabels.roomType(l10n, room.roomType)),
              FactRow(label: l10n.factBathroom, value: SearchLabels.bathroom(l10n, room.bathroomType)),
            ],
            FactRow(label: l10n.factBed, value: SearchLabels.bed(l10n, room.bedType)),
            FactRow(label: l10n.factFurnishing, value: SearchLabels.furnishing(l10n, room.furnishing)),
            FactRow(
              label: l10n.factMaxOccupancy,
              value: room.maxOccupancy == null ? null : l10n.peopleCount(room.maxOccupancy!),
            ),
          ],
          _Section(l10n.wizardStepAmenities),
          AmenityFacts(ids: listing.amenityIds),
          _Section(l10n.detailRules),
          if (SearchLabels.gender(l10n, listing.forGender) case final gender?)
            FactRow(label: l10n.forGenderLabel, value: gender),
          if (SearchLabels.couples(l10n, listing.couples) case final couples?)
            FactRow(label: l10n.couplesLabel, value: couples),
          if (SearchLabels.aircon(l10n, listing.aircon) case final aircon?)
            FactRow(label: l10n.airconLabel, value: aircon),
          FactRow(label: l10n.factCooking, value: SearchLabels.cooking(l10n, listing.cooking)),
          FactRow(label: l10n.factSmoking, value: SearchLabels.policy(l10n, listing.smoking)),
          FactRow(label: l10n.factVisitors, value: SearchLabels.policy(l10n, listing.visitors)),
          FactRow(label: l10n.factPets, value: SearchLabels.policy(l10n, listing.pets)),
          _Section(l10n.detailLocation),
          if (listing.street != null) Text(listing.street!, style: theme.textTheme.bodyLarge),
          if (listing.building != null) Text(listing.building!, style: theme.textTheme.bodyMedium),
          if (listing.town?.resolve(language) case final town?) Text(town, style: theme.textTheme.bodyLarge),
          const SizedBox(height: Space.xs),
          Text(
            l10n.detailLocationNote,
            style: theme.textTheme.bodySmall?.copyWith(color: theme.colorScheme.onSurfaceVariant),
          ),
          if (listing.availabilityConfirmedAt != null) ...[
            const SizedBox(height: Space.l),
            FactRow(
              label: l10n.factLastConfirmed,
              value: Formatters.date(listing.availabilityConfirmedAt!.toLocal(), localeName),
            ),
          ],
          if (card?.nearestStation case final station?) _SimilarRooms(listing: listing, station: station),
        ],
      ),
      bottomNavigationBar: large
          ? null
          : SafeArea(
              child: Padding(
                padding: const EdgeInsets.fromLTRB(Space.l, Space.s, Space.l, Space.s),
                child: Row(
                  spacing: Space.m,
                  children: [
                    if (whatsApp) ...[
                      Builder(
                        builder: (button) => IconButton.outlined(
                          tooltip: l10n.detailShare,
                          onPressed: () => _share(button, ref, title),
                          icon: const Icon(Icons.share_outlined),
                        ),
                      ),
                      Expanded(child: whatsAppButton),
                    ] else
                      share,
                    Expanded(child: contact),
                  ],
                ),
              ),
            ),
    );
  }

  /// Shares the title, price and basis, and the listing's public website page when the website address is set up
  /// (FR-SHR-01): first a sheet with its QR code, then the system share sheet. Never the address. A share sheet that
  /// fails to open changes nothing on the page.
  Future<void> _share(BuildContext button, WidgetRef ref, String title) async {
    final l10n = AppLocalizations.of(button);
    final box = button.findRenderObject() as RenderBox?;
    final origin = box == null ? null : box.localToGlobal(Offset.zero) & box.size;
    final price = SearchLabels.money(listing.price);
    final link = ref.read(shareLinksProvider).listing(listing.id, Localizations.localeOf(button).languageCode);
    final text = l10n.shareText(title, price, listing.basis.label(l10n));
    Future<void> shareNow() async {
      // Counted for the advertiser's statistics (a number per day, nothing about who shared); failures are ignored.
      unawaited(ref.read(myAdsRepositoryProvider).countShare(listing.id).catchError((Object _) {}));
      try {
        await ref.read(sharerProvider).shareText(link == null ? text : '$text\n$link', subject: title, origin: origin);
      } on Exception {
        // Nothing to tell: the person can simply try again.
      }
    }

    if (link == null) {
      await shareNow();
    } else {
      await showShareSheet(button, link: link, shareLink: shareNow);
    }
  }
}

/// Opens a WhatsApp chat with the advertiser, with a first message that names the ad. The number comes from the server
/// on tap and counts towards the person's daily limit, as in the contact sheet; signed out, [signedOut] asks to sign in.
class _WhatsAppButton extends ConsumerStatefulWidget {
  const _WhatsAppButton({required this.listing, required this.title, required this.signedOut});

  final ListingDetail listing;
  final String title;
  final VoidCallback signedOut;

  @override
  ConsumerState<_WhatsAppButton> createState() => _WhatsAppButtonState();
}

class _WhatsAppButtonState extends ConsumerState<_WhatsAppButton> {
  bool _busy = false;

  Future<void> _open() async {
    if (!ref.read(authControllerProvider).signedIn) {
      widget.signedOut();
      return;
    }

    final l10n = AppLocalizations.of(context);
    final messenger = ScaffoldMessenger.of(context);
    final link = ref.read(shareLinksProvider).listing(widget.listing.id, Localizations.localeOf(context).languageCode);
    setState(() => _busy = true);
    try {
      final shown = await ref.read(messagingRepositoryProvider).revealContact(widget.listing.id);
      final number = shown.where((c) => c.kind == 'whatsapp').firstOrNull?.value;
      if (number == null) {
        messenger.showSnackBar(SnackBar(content: Text(l10n.contactNone))); // hidden since the page was loaded
      } else if (mounted) {
        final text = [l10n.whatsAppAdText(widget.title), if (link != null) '$link'].join('\n');
        await openPageOrShowAddress(context, ref, whatsAppLink(number, text));
      }
    } on Exception catch (e) {
      messenger.showSnackBar(SnackBar(content: Text(contactRevealError(l10n, e))));
    } finally {
      if (mounted) {
        setState(() => _busy = false);
      }
    }
  }

  @override
  Widget build(BuildContext context) => OutlinedButton.icon(
    onPressed: _busy ? null : _open,
    icon: const Icon(Icons.chat_outlined),
    label: const _ButtonText('WhatsApp'),
  );
}

/// The words of a button at the bottom, with some room above and below for when they take two lines (Myanmar, large
/// text): a button has none of its own. One line fits into its usual height as before.
class _ButtonText extends StatelessWidget {
  const _ButtonText(this.text);

  final String text;

  @override
  Widget build(BuildContext context) => Padding(
    padding: const EdgeInsets.symmetric(vertical: Space.s),
    child: Text(text),
  );
}

class _Section extends StatelessWidget {
  const _Section(this.text);

  final String text;

  @override
  Widget build(BuildContext context) => Padding(
    padding: const EdgeInsets.only(top: Space.l, bottom: Space.s),
    child: Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      spacing: Space.l,
      children: [
        const Divider(height: 1),
        Semantics(header: true, child: Text(text, style: Theme.of(context).textTheme.titleMedium)),
      ],
    ),
  );
}

/// The listing's photos, swiped sideways, with the position ("1 / 3") when there are several and an icon to see one large.
class _Photos extends StatefulWidget {
  const _Photos({super.key, required this.ids});

  final List<String> ids;

  @override
  State<_Photos> createState() => _PhotosState();
}

class _PhotosState extends State<_Photos> {
  final _pages = PageController();
  int _page = 0;

  @override
  void dispose() {
    _pages.dispose();
    super.dispose();
  }

  Future<void> _enlarge() async {
    final last = await showPhotoViewer(context, ids: widget.ids, start: _page);
    // Back on the page, the photo that was last seen large.
    if (mounted && last != null && last < widget.ids.length && _pages.hasClients) {
      _pages.jumpToPage(last);
    }
  }

  @override
  void didUpdateWidget(_Photos old) {
    super.didUpdateWidget(old);
    // The advertiser may have removed photos meanwhile.
    if (_page >= widget.ids.length) {
      _page = widget.ids.length - 1;
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final ids = widget.ids;
    return ClipRRect(
      borderRadius: BorderRadius.circular(12),
      child: AspectRatio(
        aspectRatio: 4 / 3,
        child: Stack(
          fit: StackFit.expand,
          children: [
            PageView(
              controller: _pages,
              onPageChanged: (page) => setState(() => _page = page),
              children: [
                for (var i = 0; i < ids.length; i++)
                  Semantics(
                    image: true,
                    label: ids.length > 1
                        ? '${l10n.photoNumber(i + 1)} (${i + 1} / ${ids.length})'
                        : l10n.photoNumber(i + 1),
                    child: ListingPhoto(id: ids[i], size: PhotoSize.medium),
                  ),
              ],
            ),
            PositionedDirectional(
              end: Space.xs,
              top: Space.xs,
              child: IconButton(
                onPressed: _enlarge,
                tooltip: l10n.photoEnlarge(_page + 1),
                style: IconButton.styleFrom(
                  backgroundColor: theme.colorScheme.inverseSurface,
                  foregroundColor: theme.colorScheme.onInverseSurface,
                ),
                icon: const Icon(Icons.open_in_full, size: 20),
              ),
            ),
            if (ids.length > 1)
              PositionedDirectional(
                end: Space.s,
                bottom: Space.s,
                // Part of each photo's label already; not a target of its own.
                child: IgnorePointer(
                  child: ExcludeSemantics(
                    child: DecoratedBox(
                      decoration: BoxDecoration(
                        color: theme.colorScheme.inverseSurface,
                        borderRadius: BorderRadius.circular(Radii.m),
                      ),
                      child: Padding(
                        padding: const EdgeInsets.symmetric(horizontal: Space.s, vertical: Space.xs),
                        child: Text(
                          '${_page + 1} / ${ids.length}',
                          style: theme.textTheme.labelMedium?.copyWith(color: theme.colorScheme.onInverseSurface),
                        ),
                      ),
                    ),
                  ),
                ),
              ),
          ],
        ),
      ),
    );
  }
}
