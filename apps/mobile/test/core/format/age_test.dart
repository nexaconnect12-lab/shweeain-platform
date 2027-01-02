import 'package:flutter/widgets.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:shweeain_mobile/core/format/age.dart';
import 'package:shweeain_mobile/core/format/formatters.dart';

import '../../helpers/test_app.dart';

void main() {
  test('says how long ago an ad was posted, in its first seven days only', () async {
    final en = await stringsFor(const Locale('en'));
    final my = await stringsFor(const Locale('my'));
    String after(Duration age) => withAge(en, 'Listed', Formatters.clock().subtract(age));
    expect(after(const Duration(minutes: 59)), 'Listed (just now)');
    expect(after(const Duration(hours: 18, minutes: 30)), 'Listed (18h ago)');
    expect(after(const Duration(hours: 24)), 'Listed (1d ago)');
    expect(after(const Duration(days: 6, hours: 23)), 'Listed (6d ago)');
    expect(after(const Duration(days: 7)), 'Listed');
    // A phone whose clock is a little slow; a date in the future says nothing.
    expect(after(const Duration(minutes: -5)), 'Listed (just now)');
    expect(after(const Duration(hours: -2)), 'Listed');
    expect(withAge(my, 'x', Formatters.clock().subtract(const Duration(days: 3))), 'x (3 ရက်က)');
    // The server sends UTC.
    expect(withAge(en, 'Listed', Formatters.clock().subtract(const Duration(hours: 2)).toUtc()), 'Listed (2h ago)');
  });
}
