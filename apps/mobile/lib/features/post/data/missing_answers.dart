import 'post_models.dart';

/// Optional questions tenants often ask that this ad does not answer yet, as paths in the draft. Found on the phone
/// (FR-AI-01): it costs nothing and also works without AI help. What must be answered before publishing is the
/// server's check, on the last step.
abstract final class MissingAnswers {
  static List<String> of(DraftData data) {
    final room = _offeredRoom(data);
    return [
      if (data.text('property.ownerStaying') == null) 'property.ownerStaying',
      if (room != null)
        for (final key in ['bathroomType', 'bedType', 'furnishing'])
          if (data.text('rooms.$room.$key') == null) 'rooms.$room.$key',
      for (final path in [
        'offer.deposit.status',
        'offer.agentFee.status',
        'offer.utilities.status',
        'offer.availableFrom',
        'offer.cooking',
        'offer.visitors',
      ])
        if (data.text(path) == null) path,
      if (data.number('offer.minLeaseMonths') == null) 'offer.minLeaseMonths',
      if (data.list('offer.amenityIds').isEmpty) 'offer.amenityIds',
      if (data.photoIds.isEmpty) 'photoIds',
    ];
  }

  static int? _offeredRoom(DraftData data) {
    final indexes = data.list('offer.roomIndexes');
    final first = indexes.isNotEmpty && indexes.first is num ? (indexes.first! as num).toInt() : 0;
    return first >= 0 && first < data.rooms.length ? first : null;
  }
}
