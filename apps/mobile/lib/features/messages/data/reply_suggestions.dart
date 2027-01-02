import '../../../l10n/generated/app_localizations.dart';

/// What a message is about, as far as its words tell.
enum ReplyTopic { taken, payment, people, utilities, cooking, viewing, available, thanks }

/// The topics of [message], in the order of [ReplyTopic]. Only words of a list are looked for, on the phone itself:
/// the message goes nowhere, and a wrong guess costs no more than an answer nobody taps.
Set<ReplyTopic> topicsOf(String message) {
  final text = message.toLowerCase();
  return {
    for (final MapEntry(key: topic, value: words) in _words.entries)
      if (words.hasMatch(text)) topic,
  };
}

final _words = {
  // "Not available" and "already rented"; asked as a question it is about being available.
  ReplyTopic.taken: RegExp(
    r"\b(already|just) (rented|taken|gone)\b|(\bnot|n['’]t|\bno longer) available\b|ငှားပြီး(သွား)?(ပါ)?ပြီ(?!လား)|မရနိုင်တော့",
  ),
  ReplyTopic.payment: RegExp(r'\b(deposit|transfer|pay ?now|pay|payment|bank account)\b|စပေါ်|စရံ|ငွေလွှဲ|ကြိုပေး'),
  ReplyTopic.people: RegExp(r'\bhow many (people|persons|pax)\b|\bpax\b|ဘယ်နှစ်ယောက်|ဘယ်နှယောက်'),
  ReplyTopic.utilities: RegExp(
    r'\b(utilities|utility|electricity|water|wi-?fi|internet|pub)\b|ရေ၊? ?မီး|မီးခ|ရေဖိုး|အင်တာနက်',
  ),
  ReplyTopic.cooking: RegExp(r'\bcook(ing)?\b|ချက်လို့|ချက်ပြုတ်|ထမင်းဟင်း'),
  ReplyTopic.viewing: RegExp(
    r'\b(view(ing)?|visit|see (the|it|your)|(like|want|when can i|can i) (to )?come|come (and|over|this|today|tomorrow|on)|have a look)\b|လာကြည့်|ကြည့်လို့|ကြည့်ချင်',
  ),
  ReplyTopic.available: RegExp(
    r'\b(available|vacant|still (free|open|there))\b|\broom\b.*\bfree\b|ရနိုင်|ရသေး|လွတ်သေး|အားသေး|ငှား.{0,12}လား',
  ),
  ReplyTopic.thanks: RegExp(r'\b(thanks|thank you|thx)\b|ကျေးဇူး'),
};

/// The topics whose answer may stand in the ad.
const adTopics = {ReplyTopic.payment, ReplyTopic.people, ReplyTopic.utilities, ReplyTopic.cooking};

const _most = 3;

/// Up to three answers to a message about [topics], for the side that offers the room or the one that looks for one.
/// [fromAd] holds what the offering side's ad says, such as "Cooking: Light cooking".
List<String> suggestReplies(
  AppLocalizations l10n,
  Set<ReplyTopic> topics, {
  required bool offersRoom,
  Map<ReplyTopic, String> fromAd = const {},
}) {
  if (topics.contains(ReplyTopic.taken) && !offersRoom) {
    return [l10n.messagesAnswerTellingThanks];
  }

  final fitting = [
    for (final topic in ReplyTopic.values)
      if (topics.contains(topic)) ...offersRoom ? _offering(l10n, topic, fromAd[topic]) : _looking(l10n, topic),
  ];
  final always = offersRoom
      ? [l10n.messagesAnswerViewing, l10n.messagesAnswerPeople, l10n.messagesAnswerLater]
      : [l10n.messagesAskViewing, l10n.messagesAnswerThanks, l10n.messagesAnswerLater];
  return {...fitting, ...always}.take(_most).toList();
}

List<String> _offering(AppLocalizations l10n, ReplyTopic topic, String? fromAd) => switch (topic) {
  ReplyTopic.payment || ReplyTopic.people || ReplyTopic.utilities || ReplyTopic.cooking => [?fromAd],
  ReplyTopic.viewing => [l10n.messagesAnswerWhen, l10n.messagesAnswerOtherDay],
  ReplyTopic.available => [l10n.messagesAnswerAvailable, l10n.messagesAnswerRented],
  // "Is it already rented?", or somebody who has found another one.
  ReplyTopic.taken => [l10n.messagesAnswerAvailable, l10n.messagesAnswerRented, l10n.messagesAnswerTellingThanks],
  ReplyTopic.thanks => [l10n.messagesAnswerWelcome],
};

List<String> _looking(AppLocalizations l10n, ReplyTopic topic) => switch (topic) {
  ReplyTopic.taken => [l10n.messagesAnswerTellingThanks],
  // Money before a visit is how people are cheated.
  ReplyTopic.payment => [l10n.messagesAnswerSeeFirst],
  ReplyTopic.people => [l10n.messagesAnswerOnePerson, l10n.messagesAnswerTwoPeople],
  ReplyTopic.viewing => [l10n.messagesAnswerEvening, l10n.messagesAnswerWeekend, l10n.messagesAnswerLater],
  ReplyTopic.available => [l10n.messagesAskViewing],
  ReplyTopic.thanks => [l10n.messagesAnswerWelcome],
  ReplyTopic.utilities || ReplyTopic.cooking => [l10n.messagesAnswerThanks],
};
