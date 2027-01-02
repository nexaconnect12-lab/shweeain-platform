import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:shweeain_mobile/core/format/formatters.dart';
import 'package:shweeain_mobile/core/widgets/distance_label.dart';
import 'package:shweeain_mobile/core/widgets/fact_row.dart';
import 'package:shweeain_mobile/core/widgets/listing_card.dart';
import 'package:shweeain_mobile/core/widgets/price_label.dart';
import 'package:shweeain_mobile/core/widgets/selectable_chips.dart';
import 'package:shweeain_mobile/core/widgets/verification_badge.dart';

import '../../helpers/test_app.dart';

const _en = Locale('en');
const _my = Locale('my');

void main() {
  group('Formatters', () {
    test('money has the currency symbol and cents only when needed', () {
      expect(Formatters.money(900), r'S$900');
      expect(Formatters.money(1250), r'S$1,250');
      expect(Formatters.money(899.5), r'S$899.50');
      expect(Formatters.money(10, currency: 'MYR'), 'MYR 10');
    });

    test('distances use metres below 1 km and one decimal above', () {
      expect(Formatters.meters(450), '450');
      expect(Formatters.kilometres(1250), '1.3');
      expect(Formatters.kilometres(2000), '2.0');
    });
  });

  group('PriceLabel', () {
    for (final basis in PriceBasis.values) {
      testWidgets('always shows its basis: ${basis.apiValue}', (tester) async {
        final l10n = await stringsFor(_en);
        await pumpComponent(tester, PriceLabel(amount: 900, basis: basis));
        expect(find.text(r'S$900 / month'), findsOneWidget);
        expect(find.text(basis.label(l10n)), findsOneWidget);
        expect(find.bySemanticsLabel(l10n.priceSemantics(r'S$900', basis.label(l10n))), findsOneWidget);
      });
    }

    testWidgets('the bold price also sets the variable font weight axis', (tester) async {
      await pumpComponent(tester, const PriceLabel(amount: 900, basis: PriceBasis.perRoom));
      final style = tester.widget<Text>(find.text(r'S$900 / month')).style!;
      expect(style.fontWeight, FontWeight.w700);
      expect(style.fontVariations, contains(const FontVariation.weight(700)));
    });

    test('maps every API basis value and refuses unknown ones', () {
      for (final value in ['per_person', 'per_bed', 'per_room', 'per_property']) {
        expect(PriceBasis.fromApi(value)?.apiValue, value);
      }
      expect(PriceBasis.fromApi('per_night'), isNull);
    });

    testWidgets('Myanmar puts the period first', (tester) async {
      await pumpComponent(tester, const PriceLabel(amount: 900, basis: PriceBasis.perRoom), locale: _my);
      expect(find.text(r'တစ်လလျှင် S$900'), findsOneWidget);
      expect(find.text('အခန်းတစ်ခန်းလုံး'), findsOneWidget);
    });
  });

  group('FactRow', () {
    for (final locale in [_en, _my]) {
      testWidgets('a missing value says "not stated", never no or zero ($locale)', (tester) async {
        final l10n = await stringsFor(locale);
        await pumpComponent(
          tester,
          Column(
            children: [
              FactRow(label: l10n.factRoomType, value: null),
              FactRow.flag(
                label: l10n.factCooking,
                value: null,
                whenTrue: l10n.valueAllowed,
                whenFalse: l10n.valueNotAllowed,
              ),
            ],
          ),
          locale: locale,
        );
        expect(find.text(l10n.notStated), findsNWidgets(2));
        expect(find.text(l10n.valueNotAllowed), findsNothing);
      });
    }

    testWidgets('false is shown as false, not as unknown', (tester) async {
      final l10n = await stringsFor(_en);
      await pumpComponent(
        tester,
        FactRow.flag(
          label: l10n.factCooking,
          value: false,
          whenTrue: l10n.valueAllowed,
          whenFalse: l10n.valueNotAllowed,
        ),
      );
      expect(find.text('Not allowed'), findsOneWidget);
      expect(find.text('Not stated'), findsNothing);
      expect(find.bySemanticsLabel('Cooking: Not allowed'), findsOneWidget);
    });
  });

  group('DistanceLabel', () {
    testWidgets('always says straight line', (tester) async {
      await pumpComponent(tester, const Column(children: [DistanceLabel(meters: 450), DistanceLabel(meters: 1250)]));
      expect(find.text('About 450 m (straight line)'), findsOneWidget);
      expect(find.text('About 1.3 km (straight line)'), findsOneWidget);
    });

    testWidgets('in Myanmar too', (tester) async {
      await pumpComponent(tester, const DistanceLabel(meters: 800), locale: _my);
      expect(find.text('800 မီတာခန့် (မျဉ်းဖြောင့်)'), findsOneWidget);
    });
  });

  testWidgets('each verification badge names exactly what was checked', (tester) async {
    await pumpComponent(
      tester,
      Wrap(children: [for (final kind in VerificationKind.values) VerificationBadge(kind: kind)]),
    );
    for (final text in ['Phone verified', 'Email verified', 'Identity verified', 'Ownership verified']) {
      expect(find.text(text), findsOneWidget);
    }
  });

  testWidgets('chips select several options (OR within a category)', (tester) async {
    var selected = <String>{'A'};
    await pumpComponent(
      tester,
      StatefulBuilder(
        builder: (context, setState) => SelectableChips<String>(
          options: const ['A', 'B', 'C'],
          selected: selected,
          labelOf: (o) => 'Station $o',
          onChanged: (s) => setState(() => selected = s),
        ),
      ),
    );
    await tester.tap(find.text('Station B'));
    await tester.pumpAndSettle();
    expect(selected, {'A', 'B'});
    await tester.tap(find.text('Station A'));
    await tester.pumpAndSettle();
    expect(selected, {'B'});
    final chip = tester.widget<FilterChip>(find.widgetWithText(FilterChip, 'Station B'));
    expect(chip.selected, isTrue);
  });

  group('ListingCard', () {
    testWidgets('a sparse listing shows what is unknown and no invented station', (tester) async {
      await pumpComponent(
        tester,
        const ListingCard(
          data: ListingCardData(title: 'Bed space', priceAmount: 420, priceBasis: PriceBasis.perBed),
        ),
      );
      expect(find.text('No photo available'), findsOneWidget);
      expect(find.text('Room type: Not stated'), findsOneWidget);
      expect(find.text('Rental arrangement: Not stated'), findsOneWidget);
      expect(find.text('Available from: Not stated'), findsOneWidget);
      expect(find.textContaining('Listed'), findsNothing);
      expect(find.textContaining('Nearest MRT'), findsNothing);
      expect(find.byType(VerificationBadge), findsNothing);
      expect(find.text('per bed'), findsOneWidget);
    });

    for (final (locale, date) in [(_en, 'Jan 15, 2027'), (_my, null)]) {
      testWidgets('a complete listing shows station, distance, date and badges ($locale)', (tester) async {
        await pumpComponent(
          tester,
          SingleChildScrollView(
            child: ListingCard(
              data: ListingCardData(
                title: 'Common room',
                priceAmount: 850,
                priceBasis: PriceBasis.perRoom,
                roomType: 'Common room',
                arrangement: 'Whole room',
                stationName: 'Synthetic Harbourside',
                stationMeters: 450,
                availableFrom: DateTime(2027, 1, 15),
                verifications: const [VerificationKind.phone],
              ),
            ),
          ),
          locale: locale,
        );
        final l10n = await stringsFor(locale);
        expect(find.text(l10n.nearestStation('Synthetic Harbourside')), findsOneWidget);
        expect(find.text(l10n.distanceMeters('450')), findsOneWidget);
        expect(find.byType(VerificationBadge), findsOneWidget);
        expect(find.textContaining(l10n.notStated), findsNothing);
        if (date != null) {
          expect(find.text('Available from: $date'), findsOneWidget);
        } else {
          // Myanmar month name, Latin digits.
          final shown = find.textContaining('2027').evaluate().map((e) => (e.widget as Text).data!).single;
          expect(shown, contains('15'));
          expect(shown, contains(RegExp('[\u1000-\u109F]')));
        }
      });
    }
  });
}
