/// Advertiser onboarding data (API_DESIGN.md §9, Phase 12). Parsing is strict: a response the app cannot read is a
/// [FormatException], never a guessed default.
library;

enum AdvertiserType {
  owner('owner'),
  authorisedTenant('authorised_tenant'),
  agent('agent');

  const AdvertiserType(this.wire);

  final String wire;

  static AdvertiserType parse(Object? value) =>
      values.firstWhere((t) => t.wire == value, orElse: () => throw FormatException('advertiserType: $value'));
}

enum ContactKind {
  phone('phone'),
  whatsapp('whatsapp'),
  telegram('telegram'),
  viber('viber');

  const ContactKind(this.wire);

  final String wire;

  /// Telegram is a user name; the others are phone numbers.
  bool get isPhoneNumber => this != telegram;

  static ContactKind parse(Object? value) =>
      values.firstWhere((k) => k.wire == value, orElse: () => throw FormatException('kind: $value'));
}

class ContactChannel {
  const ContactChannel({
    required this.id,
    required this.kind,
    required this.value,
    required this.showOnListings,
    required this.verified,
    required this.canVerify,
    this.canVerifyByWhatsApp = false,
    this.codeExpiresAt,
  });

  factory ContactChannel.fromJson(Map<String, Object?> json) => ContactChannel(
    id: json['id']! as String,
    kind: ContactKind.parse(json['kind']),
    value: json['value']! as String,
    showOnListings: json['showOnListings']! as bool,
    verified: json['verified']! as bool,
    canVerify: json['canVerify']! as bool,
    canVerifyByWhatsApp: json['canVerifyByWhatsApp'] == true,
    codeExpiresAt: _date(json['codeExpiresAt']),
  );

  final String id;
  final ContactKind kind;

  /// E.164 (`+6591234567`) or a Telegram user name.
  final String value;
  final bool showOnListings;
  final bool verified;

  /// False for Telegram until a code channel exists for it.
  final bool canVerify;

  /// Can be confirmed by sending us a WhatsApp message from this number.
  final bool canVerifyByWhatsApp;

  /// Set while a sent code can still be entered.
  final DateTime? codeExpiresAt;
}

class DeclarationStatus {
  const DeclarationStatus({required this.currentVersion, required this.acceptedVersion, required this.upToDate});

  final int currentVersion;
  final int? acceptedVersion;
  final bool upToDate;

  /// Accepted once, but a newer version must be accepted again.
  bool get needsReacceptance => acceptedVersion != null && !upToDate;
}

class AdvertiserProfile {
  const AdvertiserProfile({
    required this.type,
    required this.ceaNumber,
    required this.declarations,
    required this.emailVerified,
    required this.contactVerified,
    required this.contacts,
    required this.readyToPublish,
    this.contactChecksAvailable = true,
    this.whatsAppChecksAvailable = false,
  });

  factory AdvertiserProfile.fromJson(Map<String, Object?> json) {
    final declarations = json['declarations']! as Map<String, Object?>;
    return AdvertiserProfile(
      type: AdvertiserType.parse(json['advertiserType']),
      ceaNumber: json['ceaNumber'] as String?,
      declarations: DeclarationStatus(
        currentVersion: declarations['currentVersion']! as int,
        acceptedVersion: declarations['acceptedVersion'] as int?,
        upToDate: declarations['upToDate']! as bool,
      ),
      emailVerified: json['emailVerified']! as bool,
      contactVerified: json['contactVerified']! as bool,
      contacts: [for (final c in json['contacts']! as List) ContactChannel.fromJson(c as Map<String, Object?>)],
      readyToPublish: json['readyToPublish']! as bool,
      contactChecksAvailable: json['contactChecksAvailable'] != false,
      whatsAppChecksAvailable: json['whatsAppChecksAvailable'] == true,
    );
  }

  final AdvertiserType type;

  /// Agents only. Declared by the agent and format-checked; not checked against the CEA register.
  final String? ceaNumber;
  final DeclarationStatus declarations;
  final bool emailVerified;

  /// At least one contact is confirmed and shown, so ads that offer it carry the badge.
  final bool contactVerified;
  final List<ContactChannel> contacts;
  final bool readyToPublish;

  /// False while the server cannot send codes: then tenants see no contact that is not confirmed yet.
  final bool contactChecksAvailable;

  /// WhatsApp numbers can be confirmed with a message to us.
  final bool whatsAppChecksAvailable;
}

class DeclarationItem {
  const DeclarationItem({required this.id, required this.my, required this.en});

  final String id;
  final String my;
  final String en;

  String text(String languageCode) => languageCode == 'my' ? my : en;
}

class DeclarationSet {
  const DeclarationSet({required this.version, required this.items});

  factory DeclarationSet.fromJson(Map<String, Object?> json) => DeclarationSet(
    version: json['version']! as int,
    items: [
      for (final raw in json['items']! as List)
        if (raw case {'id': final String id, 'text': {'my': final String my, 'en': final String en}})
          DeclarationItem(id: id, my: my, en: en)
        else
          throw const FormatException('declaration item'),
    ],
  );

  final int version;
  final List<DeclarationItem> items;
}

class VerificationStarted {
  const VerificationStarted({required this.expiresAt, required this.resendAfter});

  factory VerificationStarted.fromJson(Map<String, Object?> json) =>
      VerificationStarted(expiresAt: _date(json['expiresAt'])!, resendAfter: _date(json['resendAfter'])!);

  final DateTime expiresAt;
  final DateTime resendAfter;
}

/// Our WhatsApp number (digits) and the code the message to it must contain.
class WhatsAppCheckStarted {
  const WhatsAppCheckStarted({required this.number, required this.code});

  factory WhatsAppCheckStarted.fromJson(Map<String, Object?> json) =>
      WhatsAppCheckStarted(number: json['number']! as String, code: json['code']! as String);

  final String number;
  final String code;
}

DateTime? _date(Object? value) => switch (value) {
  null => null,
  final String text => DateTime.parse(text),
  _ => throw FormatException('date: $value'),
};
