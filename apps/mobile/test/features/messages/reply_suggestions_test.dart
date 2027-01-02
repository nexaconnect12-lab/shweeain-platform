import 'package:flutter/widgets.dart' show Locale;
import 'package:flutter_test/flutter_test.dart';
import 'package:shweeain_mobile/features/messages/data/reply_suggestions.dart';
import 'package:shweeain_mobile/l10n/generated/app_localizations.dart';

void main() {
  final en = lookupAppLocalizations(const Locale('en'));
  final my = lookupAppLocalizations(const Locale('my'));

  test('finds what a message is about, in English and Myanmar', () {
    final cases = {
      'Hello': <ReplyTopic>{},
      'Is this still available?': {ReplyTopic.available},
      'Is the room free?': {ReplyTopic.available},
      'Sorry, it isn’t available any more': {ReplyTopic.taken, ReplyTopic.available},
      'The room is already rented.': {ReplyTopic.taken},
      'Please pay the deposit by PayNow first': {ReplyTopic.payment},
      'How many people will stay?': {ReplyTopic.people},
      'WiFi and water?': {ReplyTopic.utilities},
      'Can I cook at home?': {ReplyTopic.cooking},
      'When can I come and see the room?': {ReplyTopic.viewing},
      // Parts of other words say nothing.
      'I see. Cookies, payroll, unavailability': <ReplyTopic>{},
      'ငှားပြီးသွားပါပြီ။': {ReplyTopic.taken},
      'ငှားပြီးပြီလား။': {ReplyTopic.available},
      'စပေါ်ငွေ ဘယ်လောက်လဲ။': {ReplyTopic.payment},
    };
    for (final MapEntry(key: text, value: topics) in cases.entries) {
      expect(topicsOf(text), topics, reason: text);
    }
  });

  test('the ready-made questions of the app itself are understood in both languages', () {
    for (final l10n in [en, my]) {
      expect(topicsOf(l10n.messagesAskAvailable), contains(ReplyTopic.available));
      expect(topicsOf(l10n.messagesAskViewing), contains(ReplyTopic.viewing));
      expect(topicsOf(l10n.messagesAskPeople), contains(ReplyTopic.people));
      expect(topicsOf(l10n.messagesAskUtilities), contains(ReplyTopic.utilities));
      expect(topicsOf(l10n.messagesAskCooking), contains(ReplyTopic.cooking));
      // And the ready-made answers by the person who gets them.
      expect(topicsOf(l10n.messagesAnswerAvailable), contains(ReplyTopic.available));
      expect(topicsOf(l10n.messagesAnswerRented), contains(ReplyTopic.taken));
      expect(topicsOf(l10n.messagesAnswerViewing), contains(ReplyTopic.viewing));
      expect(topicsOf(l10n.messagesAnswerPeople), contains(ReplyTopic.people));
      expect(topicsOf(l10n.messagesAnswerWeekend), contains(ReplyTopic.viewing));
      expect(topicsOf(l10n.messagesAnswerThanks), {ReplyTopic.thanks});
    }
  });

  test('every message gets one to three different answers', () {
    for (final offersRoom in [true, false]) {
      for (final topics in [
        <ReplyTopic>{},
        for (final topic in ReplyTopic.values) {topic},
        ReplyTopic.values.toSet(),
      ]) {
        final answers = suggestReplies(en, topics, offersRoom: offersRoom);
        expect(answers.length, inInclusiveRange(1, 3), reason: '$topics');
        expect(answers.toSet(), hasLength(answers.length));
      }
    }
  });

  test('a room that is gone is not asked about again, and money waits for a visit', () {
    expect(suggestReplies(en, {ReplyTopic.taken, ReplyTopic.available}, offersRoom: false), [
      'Thank you for telling me.',
    ]);
    expect(suggestReplies(en, {ReplyTopic.payment}, offersRoom: false).first, 'I would like to see the room first.');
  });
}
