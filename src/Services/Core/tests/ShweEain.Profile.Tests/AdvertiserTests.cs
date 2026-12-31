using System.Text.Json;
using ShweEain.Profile.Application;
using ShweEain.Profile.Domain;
using ShweEain.Profile.Infrastructure;

namespace ShweEain.Profile.Tests;

public sealed class CeaNumberTests
{
    [Theory]
    [InlineData("R123456A", "R123456A")]
    [InlineData(" r123 456a ", "R123456A")]
    [InlineData("L1234567Z", "L1234567Z")]
    public void Valid_numbers_are_normalised(string input, string expected) => Assert.Equal(expected, CeaNumbers.Normalize(input));

    [Theory]
    [InlineData("R12345A")]
    [InlineData("R1234567A")]
    [InlineData("L123456A")]
    [InlineData("X123456A")]
    [InlineData("R123456")]
    [InlineData("R12345６A")]
    public void Wrong_formats_are_refused(string input) =>
        Assert.Equal("profile.cea_number_invalid", Assert.Throws<ProfileDomainException>(() => CeaNumbers.Normalize(input)).Code);

    [Fact]
    public void Blank_is_no_number() => Assert.Null(CeaNumbers.Normalize("  "));
}

public sealed class ContactValueTests
{
    [Theory]
    [InlineData(ContactKind.Phone, "9123 4567", "+6591234567")]
    [InlineData(ContactKind.Whatsapp, "+65 9123-4567", "+6591234567")]
    [InlineData(ContactKind.Viber, "+95 (9) 123 456 789", "+959123456789")]
    [InlineData(ContactKind.Telegram, "@Ko_Aung_99", "ko_aung_99")]
    public void Values_are_normalised(ContactKind kind, string input, string expected) =>
        Assert.Equal(expected, ContactValues.Normalize(kind, input, "65"));

    [Theory]
    [InlineData(ContactKind.Phone, "1234567")]
    [InlineData(ContactKind.Phone, "+0123456789")]
    [InlineData(ContactKind.Phone, "+65 9123 4567 8901 23")]
    [InlineData(ContactKind.Phone, "call me")]
    [InlineData(ContactKind.Telegram, "@abc")]
    [InlineData(ContactKind.Telegram, "ko aung")]
    public void Bad_values_are_refused(ContactKind kind, string input) =>
        Assert.Equal("profile.contact_value_invalid", Assert.Throws<ProfileDomainException>(() => ContactValues.Normalize(kind, input, "65")).Code);
}

public sealed class WhatsAppCheckTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 2, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    private static ContactMethod Contact(ContactKind kind = ContactKind.Whatsapp) =>
        ContactMethod.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), kind, "91234567", true, "65", Now);

    [Fact]
    public void The_code_shown_to_the_person_works_only_in_a_message_from_the_number()
    {
        var contact = Contact();
        contact.StartMessageCheck("123456", Now, Lifetime, 20);
        var rules = new AdvertiserOptions().Rules;
        Assert.Equal(CodeCheck.Wrong, contact.Confirm("123456", Now, rules));
        Assert.Equal(CodeCheck.Wrong, contact.Confirm("message:123456", Now, rules));
        Assert.False(contact.ConfirmByMessage("123457", Now));
        Assert.False(contact.ConfirmByMessage("123456", Now + Lifetime));
        Assert.True(contact.ConfirmByMessage("123456", Now + TimeSpan.FromMinutes(9)));
        Assert.True(contact.VisibleToTenants);
        Assert.False(contact.ConfirmByMessage("123456", Now + TimeSpan.FromMinutes(9)));
    }

    [Fact]
    public void A_code_sent_to_the_number_does_not_work_in_a_message()
    {
        var contact = Contact();
        contact.StartVerification("123456", Now, new AdvertiserOptions().Rules);
        Assert.False(contact.ConfirmByMessage("123456", Now));
    }

    [Fact]
    public void A_new_code_is_possible_at_once_but_not_without_end()
    {
        var contact = Contact();
        contact.StartMessageCheck("111111", Now, Lifetime, 2);
        contact.StartMessageCheck("222222", Now, Lifetime, 2);
        Assert.False(contact.ConfirmByMessage("111111", Now));
        Assert.Equal("profile.code_limit", Assert.Throws<ProfileDomainException>(() => contact.StartMessageCheck("333333", Now, Lifetime, 2)).Code);
        contact.StartMessageCheck("333333", Now.AddDays(1), Lifetime, 2);
        Assert.Equal("profile.contact_not_verifiable", Assert.Throws<ProfileDomainException>(() => Contact(ContactKind.Phone).StartMessageCheck("1", Now, Lifetime, 2)).Code);
    }

    [Theory]
    [InlineData("6591234567", "1234", "0123456789abcdef", "0123456789abcdef", true)]
    [InlineData("+6591234567", "1234", "0123456789abcdef", "0123456789abcdef", false)]
    [InlineData("6591234567", "", "0123456789abcdef", "0123456789abcdef", false)]
    [InlineData("6591234567", "1234", "", "0123456789abcdef", false)]
    [InlineData("6591234567", "1234", "0123456789abcdef", "short", false)]
    public void Switched_on_it_needs_the_number_and_the_secrets(string number, string id, string secret, string token, bool valid)
    {
        var options = new WhatsAppOptions { Enabled = true, Number = number, PhoneNumberId = id, AppSecret = secret, VerifyToken = token };
        Assert.Equal(valid, !options.Validate(new System.ComponentModel.DataAnnotations.ValidationContext(options)).Any());
        Assert.Empty(new WhatsAppOptions().Validate(new System.ComponentModel.DataAnnotations.ValidationContext(options)));
    }

    [Fact]
    public void Answers_stop_at_the_daily_limit_and_a_hidden_senders_code_is_kept_once_and_for_minutes()
    {
        var memory = new WhatsAppMemory();
        Assert.True(memory.MayReply(Now, 1));
        Assert.False(memory.MayReply(Now, 1));
        Assert.True(memory.MayReply(Now.AddDays(1), 1));

        memory.Remember("SG.1", "123456", Now, Lifetime);
        Assert.Null(memory.Take("SG.2", Now));
        Assert.Equal("123456", memory.Take("SG.1", Now));
        Assert.Null(memory.Take("SG.1", Now));
        memory.Remember("SG.1", "123456", Now, Lifetime);
        Assert.Null(memory.Take("SG.1", Now + Lifetime));
    }
}

public sealed class AdvertiserProfileTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 2, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Agents_need_a_CEA_number_and_other_types_drop_it()
    {
        Assert.Equal("profile.cea_number_required",
            Assert.Throws<ProfileDomainException>(() => AdvertiserProfile.Create(Guid.CreateVersion7(), AdvertiserKind.Agent, null, Now)).Code);

        var agent = AdvertiserProfile.Create(Guid.CreateVersion7(), AdvertiserKind.Agent, "r123456a", Now);
        Assert.Equal("R123456A", agent.CeaNumber);

        agent.Change(AdvertiserKind.Owner, null, Now.AddMinutes(1));
        Assert.Null(agent.CeaNumber);
    }

    [Fact]
    public void Only_the_current_declarations_can_be_accepted()
    {
        var owner = AdvertiserProfile.Create(Guid.CreateVersion7(), AdvertiserKind.Owner, null, Now);
        Assert.Equal("profile.declarations_outdated", Assert.Throws<ProfileDomainException>(() => owner.AcceptDeclarations(1, 2, Now)).Code);

        owner.AcceptDeclarations(2, 2, Now);
        Assert.True(owner.HasAcceptedDeclarations(2));
        Assert.False(owner.HasAcceptedDeclarations(3));
    }
}

public sealed class ContactVerificationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 2, 0, 0, TimeSpan.Zero);
    private static readonly VerificationRules Rules = new(TimeSpan.FromMinutes(10), TimeSpan.FromSeconds(60), MaxSendsPerDay: 3, MaxAttempts: 3);

    private static ContactMethod Phone() => ContactMethod.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), ContactKind.Phone, "91234567", true, "65", Now);

    [Fact]
    public void The_right_code_verifies_and_is_cleared()
    {
        var contact = Phone();
        contact.StartVerification("123456", Now, Rules);
        Assert.NotNull(contact.CodeHash);
        Assert.DoesNotContain("123456", Convert.ToHexString(contact.CodeHash!), StringComparison.Ordinal);

        Assert.Equal(CodeCheck.Verified, contact.Confirm("123456", Now.AddMinutes(1), Rules));
        Assert.True(contact.IsVerified);
        Assert.Null(contact.CodeHash);
        Assert.Equal(CodeCheck.NoCode, contact.Confirm("123456", Now.AddMinutes(1), Rules));
    }

    [Fact]
    public void Wrong_codes_count_until_the_code_is_void()
    {
        var contact = Phone();
        contact.StartVerification("123456", Now, Rules);
        Assert.Equal(CodeCheck.Wrong, contact.Confirm("000000", Now, Rules));
        Assert.Equal(CodeCheck.Wrong, contact.Confirm("12345", Now, Rules));
        Assert.Equal(CodeCheck.TooManyAttempts, contact.Confirm(null, Now, Rules));
        Assert.Equal(CodeCheck.TooManyAttempts, contact.Confirm("123456", Now, Rules));
        Assert.False(contact.IsVerified);
    }

    [Fact]
    public void An_expired_code_does_not_verify()
    {
        var contact = Phone();
        contact.StartVerification("123456", Now, Rules);
        Assert.Equal(CodeCheck.Expired, contact.Confirm("123456", Now.AddMinutes(10), Rules));
        Assert.False(contact.IsVerified);
        Assert.Equal(CodeCheck.NoCode, contact.Confirm("123456", Now.AddMinutes(10), Rules));
    }

    [Fact]
    public void Resends_wait_for_the_cooldown_and_stop_at_the_daily_limit()
    {
        var contact = Phone();
        contact.StartVerification("111111", Now, Rules);
        Assert.Equal("profile.code_cooldown", Assert.Throws<ProfileDomainException>(() => contact.StartVerification("222222", Now.AddSeconds(59), Rules)).Code);

        contact.StartVerification("222222", Now.AddSeconds(60), Rules);
        Assert.Equal(CodeCheck.Wrong, contact.Confirm("111111", Now.AddSeconds(61), Rules));
        contact.StartVerification("333333", Now.AddSeconds(120), Rules);
        Assert.Equal("profile.code_limit", Assert.Throws<ProfileDomainException>(() => contact.StartVerification("444444", Now.AddSeconds(180), Rules)).Code);

        contact.StartVerification("555555", Now.AddDays(1).AddSeconds(1), Rules);
        Assert.Equal(CodeCheck.Verified, contact.Confirm("555555", Now.AddDays(1).AddSeconds(2), Rules));
    }

    [Fact]
    public void A_new_code_resets_the_attempts()
    {
        var contact = Phone();
        contact.StartVerification("111111", Now, Rules);
        contact.Confirm("000000", Now, Rules);
        contact.Confirm("000000", Now, Rules);
        contact.StartVerification("222222", Now.AddMinutes(1), Rules);
        Assert.Equal(CodeCheck.Verified, contact.Confirm("222222", Now.AddMinutes(1), Rules));
    }

    [Fact]
    public void Telegram_cannot_be_verified_yet()
    {
        var contact = ContactMethod.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), ContactKind.Telegram, "ko_aung_99", true, "65", Now);
        Assert.Equal("profile.contact_not_verifiable", Assert.Throws<ProfileDomainException>(() => contact.StartVerification("123456", Now, Rules)).Code);
    }

    [Fact]
    public void Codes_are_six_random_digits()
    {
        var codes = Enumerable.Range(0, 200).Select(_ => VerificationCodes.Create()).ToList();
        Assert.All(codes, c => Assert.True(VerificationCodes.IsWellFormed(c)));
        Assert.True(codes.Distinct().Count() > 150);
    }
}

public sealed class AdvertiserServiceTests
{
    private static readonly Guid User = Guid.CreateVersion7();

    private readonly ProfileServiceTests.FakeStore _store = new();
    private readonly ProfileServiceTests.MutableClock _clock = new(new DateTimeOffset(2026, 12, 19, 2, 0, 0, TimeSpan.Zero));
    private readonly RecordingSender _sender = new();
    private readonly FakeCatalog _catalog = new();

    private AdvertiserService Service(AdvertiserOptions? options = null) =>
        new(_store, _store, _store, _catalog, _sender, new ProfileOptions(), options ?? new AdvertiserOptions(), new WhatsAppOptions(), _clock);

    [Fact]
    public async Task Nothing_is_known_until_the_user_becomes_an_advertiser()
    {
        Assert.Null(await Service().GetAsync(User, false, default));
        Assert.Equal("profile.advertiser_required",
            (await Assert.ThrowsAsync<ProfileDomainException>(() => Service().AddContactAsync(User, ContactKind.Phone, "91234567", true, false, default))).Code);
    }

    [Fact]
    public async Task Setting_up_publishes_the_type_and_ready_needs_current_declarations()
    {
        var view = await Service().SetupAsync(User, AdvertiserKind.Owner, null, false, "c1", default);
        Assert.False(view.ReadyToPublish);
        Assert.False(view.ContactVerified);
        var changed = Assert.Single(_store.Outbox, m => m.EventType == ProfileEvents.AdvertiserChanged);
        var data = JsonDocument.Parse(changed.Payload).RootElement.GetProperty("data");
        Assert.Equal("owner", data.GetProperty("advertiserType").GetString());
        Assert.False(data.GetProperty("contactVerified").GetBoolean());

        view = await Service().AcceptDeclarationsAsync(User, 1, false, null, default);
        Assert.True(view.ReadyToPublish);
        Assert.Single(_store.Acceptances);

        _catalog.Version = 2;
        view = (await Service().GetAsync(User, false, default))!;
        Assert.False(view.ReadyToPublish);
        Assert.Equal(1, view.Declarations.AcceptedVersion);
        Assert.Equal(2, view.Declarations.CurrentVersion);
    }

    [Fact]
    public async Task A_verified_email_earns_no_badge_and_publishes_nothing()
    {
        await Service().SetupAsync(User, AdvertiserKind.Agent, "R123456A", false, null, default);
        var view = (await Service().GetAsync(User, true, default))!;
        Assert.False(view.ContactVerified);
        Assert.True(view.EmailVerified);
        Assert.Single(_store.Outbox, m => m.EventType == ProfileEvents.AdvertiserChanged);
    }

    [Fact]
    public async Task The_badge_follows_only_contacts_that_are_confirmed_and_shown()
    {
        await Service().SetupAsync(User, AdvertiserKind.Owner, null, false, null, default);
        var phone = await ConfirmedAsync(ContactKind.Phone, "91234567", show: false);
        Assert.False((await Service().GetAsync(User, false, default))!.ContactVerified);
        Assert.Single(_store.Outbox);

        // Shown but not confirmed: tenants never see it, so it earns nothing.
        await Service().AddContactAsync(User, ContactKind.Viber, "91234567", true, false, default);
        Assert.Empty((await Service().GetPublicAsync(User, default))!.VisibleContacts);

        await Service().UpdateContactAsync(User, phone, true, false, default);
        Assert.True((await Service().GetAsync(User, false, default))!.ContactVerified);
        Assert.Equal([ContactKind.Phone], (await Service().GetPublicAsync(User, default))!.VisibleContacts);
        Assert.Equal(["phone"], LastChannels());

        // A second kind is a change for Search too: an ad may offer only that one.
        await ConfirmedAsync(ContactKind.Whatsapp, "91234567", show: true);
        Assert.Equal(["phone", "whatsapp"], LastChannels());

        await Service().UpdateContactAsync(User, phone, false, false, default);
        Assert.Equal(["whatsapp"], LastChannels());
        Assert.Equal(4, _store.Outbox.Count);
    }

    [Fact]
    public async Task Without_a_code_provider_no_check_is_offered()
    {
        await Service().SetupAsync(User, AdvertiserKind.Owner, null, false, null, default);
        Assert.True((await Service().AddContactAsync(User, ContactKind.Phone, "91234567", true, false, default)).CanVerify);
        Assert.True((await Service().GetAsync(User, false, default))!.ContactChecksAvailable);

        _sender.Available = false;
        var view = (await Service().GetAsync(User, false, default))!;
        Assert.False(view.ContactChecksAvailable);
        Assert.False(Assert.Single(view.Contacts).CanVerify);
    }

    private async Task<Guid> ConfirmedAsync(ContactKind kind, string value, bool show)
    {
        var contact = await Service().AddContactAsync(User, kind, value, show, false, default);
        await Service().StartVerificationAsync(User, contact.Id, false, default);
        await Service().ConfirmVerificationAsync(User, contact.Id, _sender.Sent.Last().Code, false, null, default);
        return contact.Id;
    }

    private List<string?> LastChannels() =>
        [.. JsonDocument.Parse(_store.Outbox.Last().Payload).RootElement.GetProperty("data").GetProperty("verifiedChannels").EnumerateArray().Select(c => c.GetString())];

    [Fact]
    public async Task Event_versions_share_the_per_user_counter()
    {
        await Service().SetupAsync(User, AdvertiserKind.Owner, null, false, null, default);
        await Service().SetupAsync(User, AdvertiserKind.AuthorisedTenant, null, false, null, default);
        var versions = _store.Outbox.Select(m => m.AggregateVersion).ToList();
        Assert.Equal([1L, 2L], versions);
        Assert.Equal(2, _store.Profiles.Single().BlocksVersion);
    }

    [Fact]
    public async Task Changing_nothing_search_shows_writes_no_event()
    {
        await Service().SetupAsync(User, AdvertiserKind.Agent, "R123456A", false, null, default);
        await Service().SetupAsync(User, AdvertiserKind.Agent, "R654321B", false, null, default);
        Assert.Single(_store.Outbox);
    }

    [Fact]
    public async Task A_contact_is_verified_with_the_sent_code_and_the_badge_follows()
    {
        await Service().SetupAsync(User, AdvertiserKind.Owner, null, false, null, default);
        var contact = await Service().AddContactAsync(User, ContactKind.Whatsapp, "9123 4567", true, false, default);
        Assert.Equal("+6591234567", contact.Value);

        var started = await Service().StartVerificationAsync(User, contact.Id, false, default);
        Assert.Equal(_clock.Now.AddMinutes(10), started.ExpiresAt);
        Assert.Equal(_clock.Now.AddSeconds(60), started.ResendAfter);
        var sent = Assert.Single(_sender.Sent);
        Assert.Equal("+6591234567", sent.Value);
        Assert.Equal(Language.My, sent.Language);

        var verified = await Service().ConfirmVerificationAsync(User, contact.Id, sent.Code, false, null, default);
        Assert.NotNull(verified.VerifiedAt);
        Assert.True((await Service().GetAsync(User, false, default))!.ContactVerified);
        var last = JsonDocument.Parse(_store.Outbox.Last().Payload).RootElement.GetProperty("data");
        Assert.True(last.GetProperty("contactVerified").GetBoolean());

        Assert.True(await Service().RemoveContactAsync(User, contact.Id, false, null, default));
        Assert.False((await Service().GetAsync(User, false, default))!.ContactVerified);
        Assert.False(JsonDocument.Parse(_store.Outbox.Last().Payload).RootElement.GetProperty("data").GetProperty("contactVerified").GetBoolean());
    }

    [Fact]
    public async Task Wrong_codes_are_counted_even_though_the_request_fails()
    {
        await Service().SetupAsync(User, AdvertiserKind.Owner, null, false, null, default);
        var contact = await Service().AddContactAsync(User, ContactKind.Phone, "91234567", false, false, default);
        await Service().StartVerificationAsync(User, contact.Id, false, default);
        var options = new AdvertiserOptions();

        for (var i = 1; i < options.MaxCodeAttempts; i++)
        {
            Assert.Equal("profile.code_wrong",
                (await Assert.ThrowsAsync<ProfileDomainException>(() => Service().ConfirmVerificationAsync(User, contact.Id, "999999" == _sender.Sent[0].Code ? "888888" : "999999", false, null, default))).Code);
        }

        Assert.Equal("profile.code_attempts",
            (await Assert.ThrowsAsync<ProfileDomainException>(() => Service().ConfirmVerificationAsync(User, contact.Id, "abc", false, null, default))).Code);
        Assert.Equal("profile.code_attempts",
            (await Assert.ThrowsAsync<ProfileDomainException>(() => Service().ConfirmVerificationAsync(User, contact.Id, _sender.Sent[0].Code, false, null, default))).Code);
    }

    [Fact]
    public async Task A_failed_send_voids_the_code_but_still_counts()
    {
        await Service().SetupAsync(User, AdvertiserKind.Owner, null, false, null, default);
        var contact = await Service().AddContactAsync(User, ContactKind.Phone, "91234567", false, false, default);
        _sender.Fail = true;
        await Assert.ThrowsAsync<VerificationUnavailableException>(() => Service().StartVerificationAsync(User, contact.Id, false, default));

        Assert.Null(_store.Contacts.Single().CodeHash);
        Assert.Equal(1, _store.Contacts.Single().SendCount);
        _sender.Fail = false;
        Assert.Equal("profile.code_cooldown",
            (await Assert.ThrowsAsync<ProfileDomainException>(() => Service().StartVerificationAsync(User, contact.Id, false, default))).Code);
        _clock.Now = _clock.Now.AddMinutes(1);
        await Service().StartVerificationAsync(User, contact.Id, false, default);
    }

    [Fact]
    public async Task Without_a_provider_nothing_is_recorded()
    {
        await Service().SetupAsync(User, AdvertiserKind.Owner, null, false, null, default);
        var contact = await Service().AddContactAsync(User, ContactKind.Phone, "91234567", false, false, default);
        _sender.Available = false;
        await Assert.ThrowsAsync<VerificationUnavailableException>(() => Service().StartVerificationAsync(User, contact.Id, false, default));
        Assert.Equal(0, _store.Contacts.Single().SendCount);
        Assert.Equal(0, _store.Advertisers.Single().CodeSendCount);
    }

    [Fact]
    public async Task Removing_and_adding_a_contact_again_does_not_reset_the_daily_limit()
    {
        var options = new AdvertiserOptions { MaxSendsPerUserPerDay = 3 };
        await Service(options).SetupAsync(User, AdvertiserKind.Owner, null, false, null, default);
        for (var i = 0; i < 3; i++)
        {
            var contact = await Service(options).AddContactAsync(User, ContactKind.Phone, "91234567", false, false, default);
            await Service(options).StartVerificationAsync(User, contact.Id, false, default);
            Assert.True(await Service(options).RemoveContactAsync(User, contact.Id, false, null, default));
        }

        var again = await Service(options).AddContactAsync(User, ContactKind.Phone, "91234567", false, false, default);
        Assert.Equal("profile.code_limit",
            (await Assert.ThrowsAsync<ProfileDomainException>(() => Service(options).StartVerificationAsync(User, again.Id, false, default))).Code);
        Assert.Equal(3, _sender.Sent.Count);

        _clock.Now = _clock.Now.AddDays(1);
        await Service(options).StartVerificationAsync(User, again.Id, false, default);
    }

    [Fact]
    public async Task Codes_go_only_to_the_supported_countries()
    {
        await Service().SetupAsync(User, AdvertiserKind.Owner, null, false, null, default);
        var foreign = await Service().AddContactAsync(User, ContactKind.Phone, "+447700900123", true, false, default);
        Assert.Equal("profile.contact_not_verifiable",
            (await Assert.ThrowsAsync<ProfileDomainException>(() => Service().StartVerificationAsync(User, foreign.Id, false, default))).Code);
        Assert.Empty(_sender.Sent);

        var myanmar = await Service().AddContactAsync(User, ContactKind.Viber, "+959123456789", true, false, default);
        await Service().StartVerificationAsync(User, myanmar.Id, false, default);
        Assert.Single(_sender.Sent);
    }

    [Fact]
    public async Task Accepting_the_same_version_again_keeps_the_first_record()
    {
        await Service().SetupAsync(User, AdvertiserKind.Owner, null, false, null, default);
        var first = await Service().AcceptDeclarationsAsync(User, 1, false, null, default);
        _clock.Now = _clock.Now.AddHours(1);
        var second = await Service().AcceptDeclarationsAsync(User, 1, false, null, default);
        Assert.Single(_store.Acceptances);
        Assert.Equal(first.Declarations.AcceptedAt, second.Declarations.AcceptedAt);
    }

    [Fact]
    public async Task Only_agents_give_a_CEA_number()
    {
        Assert.Equal("profile.cea_number_not_applicable",
            (await Assert.ThrowsAsync<ProfileDomainException>(() => Service().SetupAsync(User, AdvertiserKind.Owner, "R123456A", false, null, default))).Code);
        await Service().SetupAsync(User, AdvertiserKind.Owner, "  ", false, null, default);
    }

    [Fact]
    public async Task The_republisher_also_writes_the_advertiser_snapshot()
    {
        await Service().SetupAsync(User, AdvertiserKind.Agent, "R123456A", true, null, default);
        await ConfirmedAsync(ContactKind.Phone, "91234567", show: true);
        _store.Outbox.Clear();

        await new ProfileBlockRepublisher(_store, _store, _store, _clock).RepublishAllAsync(10, default);

        var advertiser = Assert.Single(_store.Outbox, m => m.EventType == ProfileEvents.AdvertiserChanged);
        var data = JsonDocument.Parse(advertiser.Payload).RootElement.GetProperty("data");
        Assert.Equal("agent", data.GetProperty("advertiserType").GetString());
        Assert.True(data.GetProperty("contactVerified").GetBoolean());
        Assert.Equal(["phone"], LastChannels());
        var blocks = Assert.Single(_store.Outbox, m => m.EventType == ProfileEvents.BlocksChanged);
        Assert.True(advertiser.AggregateVersion > blocks.AggregateVersion);
    }

    [Fact]
    public async Task Contacts_are_limited_and_unique_per_user()
    {
        await Service().SetupAsync(User, AdvertiserKind.Owner, null, false, null, default);
        var options = new AdvertiserOptions { MaxContacts = 2 };
        await Service(options).AddContactAsync(User, ContactKind.Phone, "91234567", true, false, default);
        Assert.Equal("profile.contact_exists",
            (await Assert.ThrowsAsync<ProfileDomainException>(() => Service(options).AddContactAsync(User, ContactKind.Phone, "+65 9123 4567", true, false, default))).Code);
        await Service(options).AddContactAsync(User, ContactKind.Whatsapp, "91234567", true, false, default);
        Assert.Equal("profile.contact_limit",
            (await Assert.ThrowsAsync<ProfileDomainException>(() => Service(options).AddContactAsync(User, ContactKind.Telegram, "ko_aung_99", true, false, default))).Code);
    }

    [Fact]
    public async Task Another_users_contact_is_not_found()
    {
        var other = Guid.CreateVersion7();
        await Service().SetupAsync(other, AdvertiserKind.Owner, null, false, null, default);
        var theirs = await Service().AddContactAsync(other, ContactKind.Phone, "91234567", true, false, default);
        await Service().SetupAsync(User, AdvertiserKind.Owner, null, false, null, default);

        Assert.Equal("profile.contact_not_found",
            (await Assert.ThrowsAsync<ProfileDomainException>(() => Service().StartVerificationAsync(User, theirs.Id, false, default))).Code);
        Assert.Null(await Service().UpdateContactAsync(User, theirs.Id, false, false, default));
        Assert.False(await Service().RemoveContactAsync(User, theirs.Id, false, null, default));
    }

    [Fact]
    public async Task Standing_reports_what_publishing_needs()
    {
        Assert.Null(await Service().GetStandingAsync(User, default));
        await Service().SetupAsync(User, AdvertiserKind.Agent, "R123456A", false, null, default);
        var standing = (await Service().GetStandingAsync(User, default))!;
        Assert.True(standing.HasCeaNumber);
        Assert.False(standing.DeclarationsAccepted);
        Assert.False(standing.AccountClosing);

        await Service().AcceptDeclarationsAsync(User, 1, false, null, default);
        Assert.True((await Service().GetStandingAsync(User, default))!.DeclarationsAccepted);

        var shown = (await Service().GetPublicAsync(User, default))!;
        Assert.Equal(AdvertiserKind.Agent, shown.Kind);
        Assert.Equal("R123456A", shown.CeaNumber);
    }

    [Fact]
    public async Task Deleting_the_account_removes_the_advertiser_data()
    {
        await Service().SetupAsync(User, AdvertiserKind.Owner, null, false, null, default);
        await Service().AddContactAsync(User, ContactKind.Phone, "91234567", true, false, default);
        await Service().AcceptDeclarationsAsync(User, 1, false, null, default);
        var profiles = new ProfileService(_store, _store, new NoListings(), [], new NoAccountDeletionNotices(), new ProfileOptions { DeletionGraceDays = 1 }, _clock);
        await profiles.RequestDeletionAsync(User, default);
        _clock.Now = _clock.Now.AddDays(1);

        var result = await new AccountDeletionService(_store, _store, _store, new NoIdentity(), [], new NoAccountDeletionHold(), new NoAccountDeletionNotices(), new ProfileOptions(), _clock).RunAsync(null, default);

        Assert.Equal(1, result.Deleted);
        Assert.Empty(_store.Advertisers);
        Assert.Empty(_store.Contacts);
        Assert.Empty(_store.Acceptances);
    }

    private sealed class RecordingSender : IVerificationCodeSender
    {
        public List<VerificationMessage> Sent { get; } = [];

        public bool Fail { get; set; }

        public bool Available { get; set; } = true;

        public bool IsAvailable => Available;

        public Task SendAsync(VerificationMessage message, CancellationToken cancellationToken)
        {
            if (Fail)
            {
                throw new VerificationUnavailableException("down");
            }

            Sent.Add(message);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeCatalog : IDeclarationCatalog
    {
        public int Version { get; set; } = 1;

        public DeclarationSet Current(DateTimeOffset now) => new(Version, new DateOnly(2026, 12, 19), [new DeclarationItem("accurate", "မှန်ကန်", "True")]);
    }

    private sealed class NoListings : IListingAdvertiserLookup
    {
        public Task<Guid?> FindAdvertiserAsync(Guid listingId, CancellationToken cancellationToken) => Task.FromResult<Guid?>(null);
    }

    private sealed class NoIdentity : IIdentityProviderAdmin
    {
        public Task DeleteUserAsync(Guid userId, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task SignOutEverywhereAsync(Guid userId, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}

public sealed class DeclarationCatalogTests
{
    [Fact]
    public void The_embedded_declarations_load_in_both_languages()
    {
        var catalog = new EmbeddedDeclarationCatalog();
        var current = catalog.Current(new DateTimeOffset(2026, 12, 19, 0, 0, 0, TimeSpan.Zero));
        Assert.Equal(1, current.Version);
        Assert.NotEmpty(current.Items);
        Assert.All(current.Items, i => Assert.False(string.IsNullOrWhiteSpace(i.TextMy) || string.IsNullOrWhiteSpace(i.TextEn)));
    }

    [Fact]
    public void The_newest_version_in_force_is_current()
    {
        var catalog = new EmbeddedDeclarationCatalog([
            new DeclarationSet(1, new DateOnly(2026, 1, 1), [new DeclarationItem("a", "က", "A")]),
            new DeclarationSet(2, new DateOnly(2027, 1, 1), [new DeclarationItem("a", "က", "A")]),
        ]);
        Assert.Equal(1, catalog.Current(new DateTimeOffset(2026, 12, 31, 23, 0, 0, TimeSpan.Zero)).Version);
        Assert.Equal(2, catalog.Current(new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero)).Version);
        Assert.Throws<InvalidOperationException>(() => catalog.Current(new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void Broken_version_lists_are_refused()
    {
        Assert.Throws<InvalidOperationException>(() => new EmbeddedDeclarationCatalog([]));
        Assert.Throws<InvalidOperationException>(() => new EmbeddedDeclarationCatalog([
            new DeclarationSet(2, new DateOnly(2026, 1, 1), [new DeclarationItem("a", "က", "A")]),
            new DeclarationSet(1, new DateOnly(2027, 1, 1), [new DeclarationItem("a", "က", "A")]),
        ]));
        Assert.Throws<InvalidOperationException>(() => new EmbeddedDeclarationCatalog([
            new DeclarationSet(1, new DateOnly(2026, 1, 1), [new DeclarationItem("a", "", "A")]),
        ]));
        Assert.Throws<InvalidOperationException>(() => new EmbeddedDeclarationCatalog([
            new DeclarationSet(1, new DateOnly(2026, 1, 1), [new DeclarationItem("a", "က", "A"), new DeclarationItem("a", "ခ", "B")]),
        ]));
    }

    [Fact]
    public void The_development_log_masks_the_contact() =>
        Assert.Equal("*******4567", DevelopmentLogCodeSender.Mask("+6591234567"));
}
