import '../../../core/format/formatters.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../../search/ui/search_labels.dart';
import 'post_models.dart';

/// A title and description written from the wizard's answers in one language (FR-LST-05). The advertiser edits
/// them freely afterwards. Never mentions the block, street, postal code or unit number: those are not public (K-70,
/// FR-LST-12). The nearest station is public, so it may appear.
class DraftText {
  const DraftText(this.title, this.description);

  final String title;
  final String description;
}

abstract final class DescriptionTemplate {
  static DraftText write(AppLocalizations l10n, DraftData data, {String? nearestStation}) {
    final arrangement = _label(data.text('offer.arrangement'), (v) => SearchLabels.arrangement(l10n, v));
    final property = data.text('property.propertyType') == 'hdb' && data.text('property.flatType') != null
        ? SearchLabels.flatType(l10n, data.text('property.flatType')!)
        : _label(data.text('property.propertyType'), (v) => SearchLabels.propertyType(l10n, v));
    final room = _offeredRoom(data);
    final roomType = _label(room?['roomType'] as String?, (v) => SearchLabels.roomType(l10n, v));

    // The kind of offer may still be open; the room then gives the title.
    final what = data.text('offer.arrangement') == 'whole_room' ? roomType ?? arrangement : arrangement ?? roomType;
    // A room's title leaves out the flat type when the station says where it is (owner, 2026-12-30): "Common room near
    // Serangoon". For a whole home the type is what is on offer, so it stays.
    final home = nearestStation != null && data.text('offer.arrangement') != 'entire_property' ? null : property;
    final place = switch ((what, home, nearestStation)) {
      (final String w, final String p, final String s) => l10n.templateTitleNear(w, p, s),
      (final String w, final String p, null) => l10n.templateTitle(w, p),
      (final String w, null, final String s) => l10n.templateTitleStation(w, s),
      (final String w, null, null) => w,
      _ => '',
    };
    // Male only or female only is said in the title (owner, 2026-12-30); a whole home is not shared with a roommate.
    final gender = data.text('offer.forGender');
    final shared = place.isNotEmpty && data.text('offer.arrangement') != 'entire_property';
    final title = switch (gender) {
      'male' when shared => l10n.templateTitleForMale(place),
      'female' when shared => l10n.templateTitleForFemale(place),
      _ => place,
    };

    final lines = <String>[
      if (roomType != null) l10n.templateRoom(roomType),
      if (_label(room?['bathroomType'] as String?, (v) => SearchLabels.bathroom(l10n, v)) case final b?)
        l10n.templateBathroom(b),
      if (_label(room?['furnishing'] as String?, (v) => SearchLabels.furnishing(l10n, v)) case final f?)
        l10n.templateFurnishing(f),
      if (_rent(l10n, data) case final r?) l10n.templateRent(r),
      if (_deposit(l10n, data) case final d?) l10n.templateDeposit(d),
      if (_label(data.text('offer.utilities.status'), (v) => SearchLabels.utilities(l10n, v, null)) case final u?)
        l10n.templateUtilities(u),
      if (DateTime.tryParse(data.text('offer.availableFrom') ?? '') case final from?)
        l10n.templateAvailable(Formatters.date(from, l10n.localeName)),
      if (SearchLabels.lease(
            l10n,
            data.number('offer.minLeaseMonths')?.toInt(),
            data.number('offer.maxLeaseMonths')?.toInt(),
          )
          case final l?)
        l10n.templateLease(l),
      if (_label(gender, (v) => SearchLabels.gender(l10n, v)) case final g?) l10n.templateForGender(g),
      if (data.text('offer.couples') case 'yes') l10n.templateCouples,
      if (_label(data.text('offer.aircon'), (v) => SearchLabels.aircon(l10n, v)) case final a?) l10n.templateAircon(a),
      if (_label(data.text('offer.cooking'), (v) => SearchLabels.cooking(l10n, v)) case final c?)
        l10n.templateCooking(c),
      if (_label(data.text('offer.smoking'), (v) => SearchLabels.policy(l10n, v)) case final s?)
        l10n.templateSmoking(s),
      if (_label(data.text('offer.visitors'), (v) => SearchLabels.policy(l10n, v)) case final v?)
        l10n.templateVisitors(v),
      if (_label(data.text('offer.pets'), (v) => SearchLabels.policy(l10n, v)) case final p?) l10n.templatePets(p),
      if (data.text('property.ownerStaying') == 'yes') l10n.templateOwnerStaying,
      if (_label(data.text('offer.floor'), (v) => SearchLabels.floor(l10n, v)) case final f?) l10n.templateFloor(f),
      if (nearestStation != null) l10n.templateStation(nearestStation),
    ];

    return DraftText(title, lines.join('\n'));
  }

  static String? _label(String? value, String? Function(String value) label) => value == null ? null : label(value);

  static Map<String, Object?>? _offeredRoom(DraftData data) {
    final rooms = data.rooms;
    final indexes = data.list('offer.roomIndexes');
    final first = indexes.isNotEmpty && indexes.first is num ? (indexes.first! as num).toInt() : 0;
    return first >= 0 && first < rooms.length ? rooms[first] : null;
  }

  static String? _rent(AppLocalizations l10n, DraftData data) {
    final amount = data.number('offer.priceAmount');
    if (amount == null) {
      return null;
    }

    final money = Formatters.money(amount, currency: 'SGD');
    final basis = switch (data.text('offer.priceBasis')) {
      'per_person' => l10n.basisPerPerson,
      'per_bed' => l10n.basisPerBed,
      'per_room' => l10n.basisPerRoom,
      'per_property' => l10n.basisPerProperty,
      _ => null,
    };
    return basis == null ? l10n.pricePerMonth(money) : '${l10n.pricePerMonth(money)} ($basis)';
  }

  static String? _deposit(AppLocalizations l10n, DraftData data) {
    final status = data.text('offer.deposit.status');
    if (status == null) {
      return null;
    }

    final amount = data.number('offer.deposit.amount');
    if (amount != null && status == 'required') {
      return Formatters.money(amount, currency: 'SGD');
    }

    return SearchLabels.deposit(l10n, status, null, months: data.number('offer.deposit.months'));
  }
}
