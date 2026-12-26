import 'post_models.dart';

/// What an ad needs before it can be published, so the wizard can mark it. The server decides (`ListingService.Missing`
/// and the rules of the offer); this copy only helps the advertiser and never blocks anything.
abstract final class RequiredAnswers {
  /// Each required question that applies to this ad, as a path in the draft, and whether it is answered.
  static Map<String, bool> of(DraftData data) {
    final rooms = data.rooms;
    final hdb = data.text('property.propertyType') == 'hdb';
    final arrangement = data.text('offer.arrangement');
    final entire = arrangement == 'entire_property';
    return {
      'postalCode': data.text('postalCode') != null,
      'property.propertyType': data.text('property.propertyType') != null,
      // Rooms in an HDB flat are rented out only while the owner lives there.
      if (hdb && !entire) 'property.ownerStaying': data.text('property.ownerStaying') != null,
      'rooms': rooms.isNotEmpty,
      for (var i = 0; i < rooms.length; i++) 'rooms.$i.roomType': rooms[i]['roomType'] != null,
      'offer.arrangement': arrangement != null,
      if (arrangement != null && !entire && rooms.isNotEmpty)
        'offer.roomIndexes': data.list('offer.roomIndexes').length == 1,
      'offer.priceAmount': data.number('offer.priceAmount') != null,
      'offer.priceBasis': data.text('offer.priceBasis') != null,
      if (data.text('offer.deposit.status') == 'required')
        'offer.deposit.months':
            data.number('offer.deposit.months') != null || data.number('offer.deposit.amount') != null,
      if (data.text('offer.agentFee.status') == 'required')
        'offer.agentFee.amount': data.number('offer.agentFee.amount') != null,
      'offer.availableFrom': data.text('offer.availableFrom') != null,
      if (hdb) 'offer.minLeaseMonths': data.number('offer.minLeaseMonths') != null,
      'text': data.text('text.titleMy') != null || data.text('text.titleEn') != null,
      'contactChannels': data.list('contactChannels').isNotEmpty,
    };
  }

  /// A rent per bed is only for a bed space, one for the whole home only for the whole home.
  static bool basisFits(String basis, String? arrangement) => switch (basis) {
    'per_bed' => arrangement == null || arrangement == 'bed_space',
    'per_property' => arrangement == null || arrangement == 'entire_property',
    _ => true,
  };

  /// With one room there is nothing to choose, so the offer covers it.
  static DraftData withOnlyRoom(DraftData data) {
    final arrangement = data.text('offer.arrangement');
    return arrangement == null || arrangement == 'entire_property' || data.rooms.length != 1
        ? data
        : data.set('offer.roomIndexes', [0]);
  }
}
