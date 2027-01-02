using ShweEain.Messaging.Application;
using ShweEain.Messaging.Domain;

namespace ShweEain.Messaging.Tests;

public sealed class ConversationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid Starter = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid Owner = Guid.Parse("00000000-0000-0000-0000-0000000000b1");

    private static readonly TimeSpan Again = TimeSpan.FromMinutes(15);

    private static Conversation New() => Conversation.Start(Guid.NewGuid(), SubjectKind.Listing, Guid.NewGuid(), Starter, Owner, " Room ", null, Now);

    private static MessageText Text(string value = "Hello") => MessageText.Create(value, 2000);

    [Fact]
    public void Nobody_starts_a_conversation_about_their_own_ad()
    {
        var e = Assert.Throws<MessagingDomainException>(() => Conversation.Start(Guid.NewGuid(), SubjectKind.Listing, Guid.NewGuid(), Owner, Owner, null, null, Now));
        Assert.Equal("messaging.own_subject", e.Code);
    }

    [Fact]
    public void A_burst_of_messages_notifies_the_recipient_once_until_they_read()
    {
        var c = New();
        Assert.Equal("Room", c.TitleEn);
        Assert.True(c.Append(Guid.NewGuid(), Starter, Text(), Now, Again).Notify);
        Assert.False(c.Append(Guid.NewGuid(), Starter, Text(), Now, Again).Notify);
        Assert.Equal(2, c.UnreadFor(Owner));
        Assert.Equal(0, c.UnreadFor(Starter));

        Assert.True(c.MarkRead(Owner, 2));
        Assert.True(c.Append(Guid.NewGuid(), Starter, Text(), Now, Again).Notify);
        Assert.Equal(1, c.UnreadFor(Owner));
    }

    [Fact]
    public void An_unread_conversation_notifies_again_after_the_wait()
    {
        var c = New();
        Assert.True(c.Append(Guid.NewGuid(), Starter, Text(), Now, Again).Notify);
        Assert.False(c.Append(Guid.NewGuid(), Starter, Text(), Now.AddMinutes(14), Again).Notify);
        Assert.True(c.Append(Guid.NewGuid(), Starter, Text(), Now.AddMinutes(15), Again).Notify);

        // The wait counts from the last notification, and each side has its own.
        Assert.False(c.Append(Guid.NewGuid(), Starter, Text(), Now.AddMinutes(29), Again).Notify);
        Assert.True(c.Append(Guid.NewGuid(), Owner, Text(), Now.AddMinutes(29), Again).Notify);
        Assert.False(c.Append(Guid.NewGuid(), Owner, Text(), Now.AddMinutes(43), Again).Notify);
        Assert.True(c.Append(Guid.NewGuid(), Owner, Text(), Now.AddMinutes(44), Again).Notify);
    }

    [Fact]
    public void Replying_marks_everything_read_for_the_sender()
    {
        var c = New();
        c.Append(Guid.NewGuid(), Starter, Text(), Now, Again);
        var (reply, notify) = c.Append(Guid.NewGuid(), Owner, Text(), Now.AddMinutes(1), Again);
        Assert.True(notify);
        Assert.Equal(2, reply.Seq);
        Assert.Equal(0, c.UnreadFor(Owner));
        Assert.Equal(1, c.UnreadFor(Starter));
        Assert.Equal(Now.AddMinutes(1), c.LastMessageAt);
    }

    [Fact]
    public void Read_positions_never_move_back_or_past_the_last_message()
    {
        var c = New();
        c.Append(Guid.NewGuid(), Starter, Text(), Now, Again);
        Assert.True(c.MarkRead(Owner, 99));
        Assert.Equal(1, c.ReadSeqOf(Owner));
        Assert.False(c.MarkRead(Owner, 0));
        Assert.False(c.MarkRead(Guid.NewGuid(), 1));
    }

    [Fact]
    public void Hiding_counts_as_read_and_a_new_message_shows_it_again()
    {
        var c = New();
        c.Append(Guid.NewGuid(), Starter, Text(), Now, Again);
        c.Hide(Owner, Now);
        Assert.True(c.IsHiddenFor(Owner));
        Assert.Equal(0, c.UnreadFor(Owner));
        c.Append(Guid.NewGuid(), Starter, Text(), Now, Again);
        Assert.False(c.IsHiddenFor(Owner));
    }

    [Fact]
    public void Only_participants_write()
    {
        var e = Assert.Throws<MessagingDomainException>(() => New().Append(Guid.NewGuid(), Guid.NewGuid(), Text(), Now, Again));
        Assert.Equal("messaging.not_participant", e.Code);
    }

    [Theory]
    [InlineData("", "messaging.message_empty")]
    [InlineData("   ", "messaging.message_empty")]
    [InlineData("hi\u0000", "messaging.message_invalid_characters")]
    [InlineData("hi\u202Eevil", "messaging.message_invalid_characters")]
    [InlineData("hi\u200Bthere", "messaging.message_invalid_characters")]
    [InlineData("a\u2028b", "messaging.message_invalid_characters")]
    public void Message_text_refuses_empty_and_hidden_characters(string value, string code)
    {
        var e = Assert.Throws<MessagingDomainException>(() => MessageText.Create(value, 2000));
        Assert.Equal(code, e.Code);
    }

    [Fact]
    public void Message_text_keeps_line_breaks_and_myanmar_joiners_and_checks_length()
    {
        Assert.Equal("မင်္ဂလာပါ\nနေကောင်းလား\u200C", MessageText.Create("  မင်္ဂလာပါ\nနေကောင်းလား\u200C ", 2000).Value);
        Assert.Equal("messaging.message_too_long", Assert.Throws<MessagingDomainException>(() => MessageText.Create(new string('a', 101), 100)).Code);
    }

    [Theory]
    [InlineData("call\u200Bme")] // zero-width space
    [InlineData("abc\u202Edcba")] // right-to-left override
    [InlineData("hi\U000E0041\U000E0042")] // invisible tag characters beyond U+FFFF
    [InlineData("x\U0001BCA0y")] // shorthand format control
    [InlineData("private\uE000use")]
    [InlineData("line\u2028break")]
    public void Message_text_refuses_hidden_characters_in_every_plane(string value) =>
        Assert.Equal("messaging.message_invalid_characters", Assert.Throws<MessagingDomainException>(() => MessageText.Create(value, 2000)).Code);

    [Fact]
    public void A_lone_surrogate_is_refused() =>
        Assert.Equal("messaging.message_invalid_characters", Assert.Throws<MessagingDomainException>(() => MessageText.Create("lone" + (char)0xD800 + "x", 2000)).Code);

    [Fact]
    public void Emoji_beyond_the_basic_plane_are_allowed() => Assert.Equal("ok 👍", MessageText.Create("ok 👍", 2000).Value);

    [Fact]
    public void Report_details_errors_name_the_details()
    {
        var c = New();
        var e = Assert.Throws<MessagingDomainException>(() => ConversationReport.Create(Guid.NewGuid(), c, Starter, null, ReportReason.Spam, new string('a', 501), null, Now));
        Assert.Equal("messaging.details_too_long", e.Code);
    }

    [Fact]
    public void A_report_names_the_other_participant()
    {
        var c = New();
        var report = ConversationReport.Create(Guid.NewGuid(), c, Owner, null, ReportReason.Scam, "  asked for a deposit ", "text", Now);
        Assert.Equal(Starter, report.ReportedUserId);
        Assert.Equal("asked for a deposit", report.Details);
        Assert.Throws<MessagingDomainException>(() => ConversationReport.Create(Guid.NewGuid(), c, Guid.NewGuid(), null, ReportReason.Spam, null, null, Now));
    }
}

public sealed class MessagingServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid Tenant = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid Advertiser = Guid.Parse("00000000-0000-0000-0000-0000000000b1");
    private static readonly Guid ListingId = Guid.Parse("00000000-0000-0000-0000-0000000000c1");
    private static readonly Guid RequestId = Guid.Parse("00000000-0000-0000-0000-0000000000d1");

    private readonly InMemoryMessaging _store = new();
    private readonly FakePorts _ports = new();
    private readonly MutableClock _clock = new(Now);
    private readonly MessagingOptions _options = new() { NewConversationsPerDay = 2, ContactRevealsPerDay = 2, MessagePageSize = 2, ConversationPageSize = 2 };

    public MessagingServiceTests()
    {
        _ports.Listings[ListingId] = new ListingSubject(Advertiser, true, new HashSet<string> { "in_app_chat", "phone", "whatsapp" }, "Room near Bishan", null);
        _ports.Requests[RequestId] = new RequestSubject(Tenant, true);
        _ports.Contacts[Advertiser] = [new ShownContact("phone", "+6581234567"), new ShownContact("telegram", "room_owner")];
    }

    private MessagingService Service() => new(_store, _store, _ports, _ports, _ports, _ports, _ports, _ports, _options, _clock);

    [Fact]
    public async Task A_message_with_an_offensive_word_is_neither_started_sent_nor_edited_in()
    {
        var s = Service();
        async Task RefusedAsync(Func<Task> action) =>
            Assert.Equal("messaging.message_offensive", (await Assert.ThrowsAsync<MessagingDomainException>(action)).Code);

        await RefusedAsync(() => s.StartAsync(Tenant, true, SubjectKind.Listing, ListingId, "offensive", CancellationToken.None));
        Assert.Empty(_store.Outbox);

        var started = await s.StartAsync(Tenant, true, SubjectKind.Listing, ListingId, "Hello", CancellationToken.None);
        var id = started.Conversation.Id;
        await RefusedAsync(() => s.StartAsync(Tenant, true, SubjectKind.Listing, ListingId, "offensive", CancellationToken.None));
        await RefusedAsync(() => s.SendAsync(Tenant, id, "offensive", null, CancellationToken.None));
        await RefusedAsync(() => s.EditAsync(Tenant, id, started.Message.Id, "offensive", CancellationToken.None));
        Assert.Single(_store.Outbox);
        Assert.Single(_ports.LiveMessages);
    }

    [Fact]
    public async Task Starting_creates_the_conversation_writes_an_event_and_tells_both_sides()
    {
        var started = await Service().StartAsync(Tenant, true, SubjectKind.Listing, ListingId, "Is it available?", CancellationToken.None);

        Assert.True(started.Created);
        Assert.Equal("starter", started.Conversation.Role);
        Assert.Equal("Room near Bishan", started.Conversation.TitleEn);
        Assert.True(started.Message.Mine);
        var outbox = Assert.Single(_store.Outbox);
        Assert.Equal(MessagingEvents.MessageReceivedType, outbox.EventType);
        Assert.Contains(Advertiser.ToString(), outbox.Payload, StringComparison.Ordinal);
        Assert.DoesNotContain("available", outbox.Payload, StringComparison.Ordinal);
        Assert.Equal((Tenant, Advertiser), Assert.Single(_ports.LiveMessages));
    }

    [Fact]
    public async Task Starting_again_about_the_same_subject_adds_to_the_existing_conversation()
    {
        var first = await Service().StartAsync(Tenant, true, SubjectKind.Listing, ListingId, "Hello", CancellationToken.None);
        var second = await Service().StartAsync(Tenant, true, SubjectKind.Listing, ListingId, "Hello again", CancellationToken.None);

        Assert.False(second.Created);
        Assert.Equal(first.Conversation.Id, second.Conversation.Id);
        Assert.Equal(2, second.Message.Seq);
        Assert.Single(_store.Outbox); // the advertiser has not read the first message yet
    }

    [Fact]
    public async Task Starting_needs_a_verified_email_a_live_subject_that_takes_chat_and_no_block()
    {
        var s = Service();
        Assert.Equal("messaging.email_unverified", (await Assert.ThrowsAsync<MessagingDomainException>(() => s.StartAsync(Tenant, false, SubjectKind.Listing, ListingId, "Hi", CancellationToken.None))).Code);
        Assert.Equal("messaging.subject_unavailable", (await Assert.ThrowsAsync<MessagingDomainException>(() => s.StartAsync(Tenant, true, SubjectKind.Listing, Guid.NewGuid(), "Hi", CancellationToken.None))).Code);
        Assert.Equal("messaging.own_subject", (await Assert.ThrowsAsync<MessagingDomainException>(() => s.StartAsync(Advertiser, true, SubjectKind.Listing, ListingId, "Hi", CancellationToken.None))).Code);

        _ports.Listings[ListingId] = _ports.Listings[ListingId] with { OffersChat = false };
        Assert.Equal("messaging.chat_not_offered", (await Assert.ThrowsAsync<MessagingDomainException>(() => s.StartAsync(Tenant, true, SubjectKind.Listing, ListingId, "Hi", CancellationToken.None))).Code);

        _ports.Listings[ListingId] = _ports.Listings[ListingId] with { OffersChat = true };
        _ports.Blocks.Add((Advertiser, Tenant)); // the advertiser blocked the tenant
        Assert.Equal("messaging.blocked", (await Assert.ThrowsAsync<MessagingDomainException>(() => s.StartAsync(Tenant, true, SubjectKind.Listing, ListingId, "Hi", CancellationToken.None))).Code);

        _ports.Blocks.Clear();
        _ports.Closing.Add(Tenant);
        Assert.Equal("messaging.account_closing", (await Assert.ThrowsAsync<MessagingDomainException>(() => s.StartAsync(Tenant, true, SubjectKind.Listing, ListingId, "Hi", CancellationToken.None))).Code);
        Assert.Empty(_store.Conversations);
    }

    [Fact]
    public async Task An_advertiser_can_message_the_poster_of_a_room_request()
    {
        var started = await Service().StartAsync(Advertiser, true, SubjectKind.WantedRequest, RequestId, "I have a room", CancellationToken.None);
        Assert.Equal(Tenant, _store.Conversations.Single().OwnerId);
        Assert.Null(started.Conversation.TitleEn);
    }

    [Fact]
    public async Task New_conversations_are_limited_per_day()
    {
        var s = Service();
        _ports.Requests[Guid.Parse("00000000-0000-0000-0000-0000000000d2")] = new RequestSubject(Guid.NewGuid(), true);
        _ports.Requests[Guid.Parse("00000000-0000-0000-0000-0000000000d3")] = new RequestSubject(Guid.NewGuid(), true);
        await s.StartAsync(Advertiser, true, SubjectKind.WantedRequest, RequestId, "1", CancellationToken.None);
        await s.StartAsync(Advertiser, true, SubjectKind.WantedRequest, Guid.Parse("00000000-0000-0000-0000-0000000000d2"), "2", CancellationToken.None);
        var e = await Assert.ThrowsAsync<MessagingDomainException>(() => s.StartAsync(Advertiser, true, SubjectKind.WantedRequest, Guid.Parse("00000000-0000-0000-0000-0000000000d3"), "3", CancellationToken.None));
        Assert.Equal("messaging.daily_limit", e.Code);

        _clock.Now = Now.AddDays(1).AddMinutes(1);
        await s.StartAsync(Advertiser, true, SubjectKind.WantedRequest, Guid.Parse("00000000-0000-0000-0000-0000000000d3"), "3", CancellationToken.None);
    }

    [Fact]
    public async Task Sending_is_refused_across_a_block_and_to_strangers_the_conversation_is_not_found()
    {
        var s = Service();
        var id = (await s.StartAsync(Tenant, true, SubjectKind.Listing, ListingId, "Hi", CancellationToken.None)).Conversation.Id;

        Assert.Equal("messaging.not_found", (await Assert.ThrowsAsync<MessagingDomainException>(() => s.SendAsync(Guid.NewGuid(), id, "Hi", null, CancellationToken.None))).Code);
        Assert.Null(await s.GetMessagesAsync(Guid.NewGuid(), id, null, CancellationToken.None));

        _ports.Blocks.Add((Tenant, Advertiser));
        Assert.Equal("messaging.blocked", (await Assert.ThrowsAsync<MessagingDomainException>(() => s.SendAsync(Advertiser, id, "Hi", null, CancellationToken.None))).Code);
        var page = await s.GetMessagesAsync(Advertiser, id, null, CancellationToken.None);
        Assert.False(page!.Conversation.CanSend);
        Assert.Single(page.Items); // the history stays readable
    }

    [Fact]
    public async Task Messages_page_newest_first_and_reading_tells_the_other_side()
    {
        var s = Service();
        var id = (await s.StartAsync(Tenant, true, SubjectKind.Listing, ListingId, "1", CancellationToken.None)).Conversation.Id;
        await s.SendAsync(Tenant, id, "2", null, CancellationToken.None);
        await s.SendAsync(Tenant, id, "3", null, CancellationToken.None);

        var page = await s.GetMessagesAsync(Advertiser, id, null, CancellationToken.None);
        Assert.Equal(["3", "2"], page!.Items.Select(m => m.Body));
        Assert.Equal(3, page.Conversation.Unread);
        Assert.Equal(2, page.NextBeforeSeq);
        var older = await s.GetMessagesAsync(Advertiser, id, page.NextBeforeSeq, CancellationToken.None);
        Assert.Equal(["1"], older!.Items.Select(m => m.Body));
        Assert.Null(older.NextBeforeSeq);

        Assert.True(await s.MarkReadAsync(Advertiser, id, 3, CancellationToken.None));
        Assert.Equal((Tenant, id, 3L), Assert.Single(_ports.LiveReads));
        Assert.Equal(0, await s.UnreadTotalAsync(Advertiser, CancellationToken.None));
        Assert.False(await s.MarkReadAsync(Guid.NewGuid(), id, 3, CancellationToken.None));
    }

    [Fact]
    public async Task The_list_pages_by_cursor_and_hides_hidden_conversations()
    {
        var s = Service();
        foreach (var n in new[] { 2, 3, 4 })
        {
            var request = Guid.Parse($"00000000-0000-0000-0000-0000000000e{n}");
            _ports.Requests[request] = new RequestSubject(Tenant, true);
            _options.NewConversationsPerDay = 10;
            _clock.Now = Now.AddMinutes(n);
            await s.StartAsync(Advertiser, true, SubjectKind.WantedRequest, request, $"m{n}", CancellationToken.None);
        }

        var first = await s.ListAsync(Tenant, null, CancellationToken.None);
        Assert.Equal(["m4", "m3"], first.Items.Select(c => c.LastMessage));
        Assert.All(first.Items, c => Assert.Null(c.CanSend));
        var second = await s.ListAsync(Tenant, first.NextCursor, CancellationToken.None);
        Assert.Equal(["m2"], second.Items.Select(c => c.LastMessage));
        Assert.Null(second.NextCursor);

        Assert.True(await s.HideAsync(Tenant, first.Items[0].Id, CancellationToken.None));
        Assert.Equal(["m3", "m2"], (await s.ListAsync(Tenant, null, CancellationToken.None)).Items.Select(c => c.LastMessage));
        Assert.Equal("messaging.invalid_cursor", (await Assert.ThrowsAsync<MessagingDomainException>(() => s.ListAsync(Tenant, "nope", CancellationToken.None))).Code);
    }

    [Fact]
    public async Task A_report_copies_the_evidence_and_can_block()
    {
        var s = Service();
        var id = (await s.StartAsync(Tenant, true, SubjectKind.Listing, ListingId, "Hi", CancellationToken.None)).Conversation.Id;
        var (_, scam) = await s.SendAsync(Advertiser, id, "Pay the deposit by transfer first", null, CancellationToken.None);

        Assert.True(await s.ReportAsync(Tenant, id, scam.Id, ReportReason.Scam, null, block: true, CancellationToken.None));
        var report = Assert.Single(_store.Reports);
        Assert.Equal(Advertiser, report.ReportedUserId);
        Assert.Equal("Pay the deposit by transfer first", report.Evidence);
        Assert.Equal((Tenant, Advertiser, (Guid?)ListingId), Assert.Single(_ports.BlockCalls));

        // The Admin module is told (IDs and reason only, never the evidence), and moderators can read it back.
        var filed = Assert.Single(_store.Outbox, o => o.EventType == MessagingEvents.ReportFiledType);
        Assert.Equal(report.Id, filed.AggregateId);
        Assert.Contains("\"reason\":\"scam\"", filed.Payload, StringComparison.Ordinal);
        Assert.DoesNotContain("deposit", filed.Payload, StringComparison.Ordinal);
        var read = Assert.Single(await s.ReportsAsync([report.Id], CancellationToken.None));
        Assert.Equal(("Pay the deposit by transfer first", (Guid?)ListingId), (read.Evidence, read.SubjectId));
        Assert.Empty(await s.ReportsAsync([], CancellationToken.None));

        // Your own message, or a stranger's conversation, cannot be reported.
        var own = (await s.GetMessagesAsync(Tenant, id, null, CancellationToken.None))!.Items.Single(m => m.Mine);
        Assert.False(await s.ReportAsync(Tenant, id, own.Id, ReportReason.Spam, null, false, CancellationToken.None));
        Assert.False(await s.ReportAsync(Guid.NewGuid(), id, null, ReportReason.Spam, null, false, CancellationToken.None));
    }

    [Fact]
    public async Task Blocking_from_a_conversation_blocks_the_other_participant()
    {
        var s = Service();
        var id = (await s.StartAsync(Advertiser, true, SubjectKind.WantedRequest, RequestId, "Hi", CancellationToken.None)).Conversation.Id;
        Assert.True(await s.BlockAsync(Tenant, id, CancellationToken.None));
        Assert.Equal((Tenant, Advertiser, (Guid?)null), Assert.Single(_ports.BlockCalls));
        Assert.False(await s.BlockAsync(Guid.NewGuid(), id, CancellationToken.None));
    }

    [Fact]
    public async Task An_advertiser_blocking_a_tenant_does_not_name_their_own_listing_as_the_source()
    {
        var s = Service();
        var id = (await s.StartAsync(Tenant, true, SubjectKind.Listing, ListingId, "Hi", CancellationToken.None)).Conversation.Id;
        Assert.True(await s.BlockAsync(Advertiser, id, CancellationToken.None));
        Assert.Equal((Advertiser, Tenant, (Guid?)null), Assert.Single(_ports.BlockCalls));
    }

    [Fact]
    public async Task Reporting_again_adds_nothing_reports_are_limited_per_day_and_closing_accounts_cannot_report()
    {
        var s = Service();
        var id = (await s.StartAsync(Tenant, true, SubjectKind.Listing, ListingId, "Hi", CancellationToken.None)).Conversation.Id;
        var (_, m1) = await s.SendAsync(Advertiser, id, "one", null, CancellationToken.None);
        var (_, m2) = await s.SendAsync(Advertiser, id, "two", null, CancellationToken.None);
        _options.ReportsPerDay = 2;

        Assert.True(await s.ReportAsync(Tenant, id, null, ReportReason.Spam, null, false, CancellationToken.None));
        Assert.True(await s.ReportAsync(Tenant, id, null, ReportReason.Spam, null, false, CancellationToken.None));
        Assert.Single(_store.Reports);
        Assert.Single(_store.Outbox, o => o.EventType == MessagingEvents.ReportFiledType);
        Assert.True(await s.ReportAsync(Tenant, id, m1.Id, ReportReason.Spam, null, false, CancellationToken.None));
        Assert.Equal(2, _store.Reports.Count);
        Assert.Equal("messaging.daily_limit", (await Assert.ThrowsAsync<MessagingDomainException>(() => s.ReportAsync(Tenant, id, m2.Id, ReportReason.Spam, null, false, CancellationToken.None))).Code);

        _ports.Closing.Add(Tenant);
        Assert.Equal("messaging.account_closing", (await Assert.ThrowsAsync<MessagingDomainException>(() => s.ReportAsync(Tenant, id, null, ReportReason.Other, null, false, CancellationToken.None))).Code);
    }

    [Fact]
    public async Task Contact_reveal_shows_only_consented_channels_the_listing_offers_and_is_limited()
    {
        var s = Service();
        var result = await s.RevealContactAsync(Tenant, true, ListingId, CancellationToken.None);
        Assert.Equal([new ShownContact("phone", "+6581234567")], result.Channels); // telegram is not offered by this listing

        // The same listing again does not count.
        await s.RevealContactAsync(Tenant, true, ListingId, CancellationToken.None);
        Assert.Single(_store.Reveals);

        var second = Guid.NewGuid();
        var third = Guid.NewGuid();
        _ports.Listings[second] = _ports.Listings[ListingId];
        _ports.Listings[third] = _ports.Listings[ListingId];
        await s.RevealContactAsync(Tenant, true, second, CancellationToken.None);
        Assert.Equal("messaging.daily_limit", (await Assert.ThrowsAsync<MessagingDomainException>(() => s.RevealContactAsync(Tenant, true, third, CancellationToken.None))).Code);
        Assert.Equal(2, _store.Reveals.Count);
    }

    [Fact]
    public async Task Contact_reveal_is_refused_unverified_blocked_or_for_your_own_listing()
    {
        var s = Service();
        Assert.Equal("messaging.email_unverified", (await Assert.ThrowsAsync<MessagingDomainException>(() => s.RevealContactAsync(Tenant, false, ListingId, CancellationToken.None))).Code);
        Assert.Equal("messaging.own_subject", (await Assert.ThrowsAsync<MessagingDomainException>(() => s.RevealContactAsync(Advertiser, true, ListingId, CancellationToken.None))).Code);
        _ports.Blocks.Add((Tenant, Advertiser));
        Assert.Equal("messaging.blocked", (await Assert.ThrowsAsync<MessagingDomainException>(() => s.RevealContactAsync(Tenant, true, ListingId, CancellationToken.None))).Code);
        Assert.Empty(_store.Reveals);
    }

    [Fact]
    public async Task A_listing_with_no_shown_channels_reveals_nothing_and_counts_nothing()
    {
        _ports.Contacts[Advertiser] = [];
        Assert.Empty((await Service().RevealContactAsync(Tenant, true, ListingId, CancellationToken.None)).Channels);
        Assert.Empty(_store.Reveals);
    }

    [Fact]
    public async Task A_reply_quotes_the_beginning_of_the_message_and_only_one_the_writer_can_see()
    {
        var s = Service();
        var start = await s.StartAsync(Tenant, true, SubjectKind.Listing, ListingId, new string('a', 119) + "👍 and more", CancellationToken.None);
        var id = start.Conversation.Id;
        Assert.Null(start.Message.ReplyTo);

        var (_, reply) = await s.SendAsync(Advertiser, id, "Yes", start.Message.Id, CancellationToken.None);
        Assert.Equal(new QuoteView(start.Message.Id, false, new string('a', 119), false), reply.ReplyTo);
        var page = await s.GetMessagesAsync(Tenant, id, null, CancellationToken.None);
        Assert.True(page!.Items[0].ReplyTo!.Mine);

        // Deleted for the tenant: they no longer see the text in the quote, the advertiser still does.
        await s.HideMessageAsync(Tenant, id, start.Message.Id, CancellationToken.None);
        var mine = Assert.Single((await s.GetMessagesAsync(Tenant, id, null, CancellationToken.None))!.Items);
        Assert.Null(mine.ReplyTo!.Body);
        Assert.NotNull((await s.GetMessagesAsync(Advertiser, id, null, CancellationToken.None))!.Items[0].ReplyTo!.Body);

        foreach (var gone in new[] { start.Message.Id, Guid.NewGuid() })
        {
            Assert.Equal("messaging.message_not_found", (await Assert.ThrowsAsync<MessagingDomainException>(() => s.SendAsync(Tenant, id, "Hi", gone, CancellationToken.None))).Code);
        }
    }

    [Fact]
    public async Task Reactions_belong_to_each_side_notify_nobody_and_stop_at_a_block()
    {
        var s = Service();
        var start = await s.StartAsync(Tenant, true, SubjectKind.Listing, ListingId, "Hello", CancellationToken.None);
        var (id, message, events) = (start.Conversation.Id, start.Message.Id, _store.Outbox.Count);
        await s.ReactAsync(Advertiser, id, message, MessageReaction.Like, CancellationToken.None);
        await s.ReactAsync(Advertiser, id, message, MessageReaction.Like, CancellationToken.None); // again: nothing changes
        await s.ReactAsync(Tenant, id, message, MessageReaction.Thanks, CancellationToken.None);
        Assert.Equal([(Advertiser, Tenant, MessageReaction.Like), (Tenant, Advertiser, MessageReaction.Thanks)], _ports.LiveReactions);
        Assert.Equal(events, _store.Outbox.Count);
        var seen = Assert.Single((await s.GetMessagesAsync(Advertiser, id, null, CancellationToken.None))!.Items);
        Assert.Equal((MessageReaction.Like, MessageReaction.Thanks), (seen.MyReaction, seen.OtherReaction));

        Assert.Equal("messaging.not_found", (await Assert.ThrowsAsync<MessagingDomainException>(() => s.ReactAsync(Guid.NewGuid(), id, message, MessageReaction.Like, CancellationToken.None))).Code);
        _ports.Blocks.Add((Tenant, Advertiser));
        Assert.Equal("messaging.blocked", (await Assert.ThrowsAsync<MessagingDomainException>(() => s.ReactAsync(Advertiser, id, message, MessageReaction.Sad, CancellationToken.None))).Code);
        await s.ReactAsync(Advertiser, id, message, null, CancellationToken.None);
        Assert.Null(_store.Messages.Single().RecipientReaction);
    }

    [Fact]
    public async Task Deleting_for_me_hides_a_message_from_me_only_and_it_stays_evidence()
    {
        var s = Service();
        var start = await s.StartAsync(Tenant, true, SubjectKind.Listing, ListingId, "Hello", CancellationToken.None);
        var id = start.Conversation.Id;
        var (_, scam) = await s.SendAsync(Advertiser, id, "Pay first", null, CancellationToken.None);
        await s.HideMessageAsync(Tenant, id, scam.Id, CancellationToken.None);

        Assert.Equal([(Tenant, scam.Id)], _ports.LiveHidden);
        Assert.Equal("Hello", (await s.ListAsync(Tenant, null, CancellationToken.None)).Items.Single().LastMessage);
        Assert.Equal(0, await s.UnreadTotalAsync(Tenant, CancellationToken.None));
        Assert.Equal("Pay first", (await s.ListAsync(Advertiser, null, CancellationToken.None)).Items.Single().LastMessage);
        Assert.Equal("messaging.message_not_found", (await Assert.ThrowsAsync<MessagingDomainException>(() => s.HideMessageAsync(Tenant, id, scam.Id, CancellationToken.None))).Code);

        Assert.True(await s.ReportAsync(Tenant, id, null, ReportReason.Scam, null, false, CancellationToken.None));
        Assert.Equal("Pay first", _store.Reports.Single().Evidence);

        // Everything deleted: the conversation stays, without a preview.
        await s.HideMessageAsync(Tenant, id, start.Message.Id, CancellationToken.None);
        Assert.Null((await s.ListAsync(Tenant, null, CancellationToken.None)).Items.Single().LastMessage);
        Assert.Empty((await s.GetMessagesAsync(Tenant, id, null, CancellationToken.None))!.Items);
    }

    [Fact]
    public async Task A_message_can_be_edited_for_a_while_by_its_sender_and_a_report_shows_every_version()
    {
        var s = Service();
        var start = await s.StartAsync(Tenant, true, SubjectKind.Listing, ListingId, "Hello", CancellationToken.None);
        var id = start.Conversation.Id;
        var (_, sent) = await s.SendAsync(Advertiser, id, "Pay S$500 first", null, CancellationToken.None);
        Assert.Equal(_clock.Now.AddMinutes(15), sent.EditableUntil);
        var events = _store.Outbox.Count;

        _clock.Now = _clock.Now.AddMinutes(15);
        var edited = await s.EditAsync(Advertiser, id, sent.Id, " See the room first ", CancellationToken.None);
        Assert.Equal(("See the room first", true), (edited.Body, edited.Edited));
        await s.EditAsync(Advertiser, id, sent.Id, "See the room first", CancellationToken.None); // the same text: nothing changes
        Assert.Equal([(Advertiser, Tenant, sent.Id)], _ports.LiveChanges);
        Assert.Equal(events, _store.Outbox.Count);
        var seen = (await s.GetMessagesAsync(Tenant, id, null, CancellationToken.None))!.Items[0];
        Assert.Equal(("See the room first", true, null), (seen.Body, seen.Edited, seen.EditableUntil));
        Assert.Equal("See the room first", (await s.ListAsync(Tenant, null, CancellationToken.None)).Items.Single().LastMessage);
        Assert.Equal("See the room first", (await s.SendAsync(Tenant, id, "Ok", sent.Id, CancellationToken.None)).Message.ReplyTo!.Body);

        // Only the sender, only with a text, not across a block and not later.
        Assert.Equal("messaging.message_not_found", (await Assert.ThrowsAsync<MessagingDomainException>(() => s.EditAsync(Tenant, id, sent.Id, "x", CancellationToken.None))).Code);
        Assert.Equal("messaging.message_empty", (await Assert.ThrowsAsync<MessagingDomainException>(() => s.EditAsync(Advertiser, id, sent.Id, " ", CancellationToken.None))).Code);
        _ports.Blocks.Add((Tenant, Advertiser));
        Assert.Equal("messaging.blocked", (await Assert.ThrowsAsync<MessagingDomainException>(() => s.EditAsync(Advertiser, id, sent.Id, "x", CancellationToken.None))).Code);
        _ports.Blocks.Clear();
        _clock.Now = _clock.Now.AddSeconds(1);
        Assert.Equal("messaging.edit_closed", (await Assert.ThrowsAsync<MessagingDomainException>(() => s.EditAsync(Advertiser, id, sent.Id, "x", CancellationToken.None))).Code);

        Assert.True(await s.ReportAsync(Tenant, id, sent.Id, ReportReason.Scam, null, false, CancellationToken.None));
        Assert.Equal("Pay S$500 first\n[edited] See the room first", _store.Reports.Single().Evidence);
    }

    [Fact]
    public async Task One_message_can_be_edited_only_so_often()
    {
        var s = Service();
        var start = await s.StartAsync(Tenant, true, SubjectKind.Listing, ListingId, "0", CancellationToken.None);
        MessageView? last = null;
        for (var i = 1; i <= 10; i++)
        {
            last = await s.EditAsync(Tenant, start.Conversation.Id, start.Message.Id, $"{i}", CancellationToken.None);
        }

        Assert.Null(last!.EditableUntil);
        Assert.Equal("messaging.edit_closed", (await Assert.ThrowsAsync<MessagingDomainException>(() => s.EditAsync(Tenant, start.Conversation.Id, start.Message.Id, "11", CancellationToken.None))).Code);
    }

    [Fact]
    public async Task Deleting_for_everyone_leaves_a_placeholder_for_both_and_the_text_only_for_a_report()
    {
        var s = Service();
        var start = await s.StartAsync(Tenant, true, SubjectKind.Listing, ListingId, "Hello", CancellationToken.None);
        var id = start.Conversation.Id;
        var (_, scam) = await s.SendAsync(Advertiser, id, "Pay first", start.Message.Id, CancellationToken.None);
        var (_, reply) = await s.SendAsync(Tenant, id, "Why?", scam.Id, CancellationToken.None);
        await s.ReactAsync(Tenant, id, scam.Id, MessageReaction.Sad, CancellationToken.None);

        Assert.Equal("messaging.message_not_found", (await Assert.ThrowsAsync<MessagingDomainException>(() => s.DeleteMessageAsync(Tenant, id, scam.Id, CancellationToken.None))).Code);
        _clock.Now = _clock.Now.AddDays(3);
        _ports.Blocks.Add((Tenant, Advertiser)); // also after being blocked
        await s.DeleteMessageAsync(Advertiser, id, scam.Id, CancellationToken.None);
        await s.DeleteMessageAsync(Advertiser, id, scam.Id, CancellationToken.None); // again: nothing changes
        _ports.Blocks.Clear();
        Assert.Equal([(Advertiser, Tenant, scam.Id)], _ports.LiveChanges);

        foreach (var viewer in new[] { Tenant, Advertiser })
        {
            var items = (await s.GetMessagesAsync(viewer, id, null, CancellationToken.None))!.Items;
            var gone = items[1];
            Assert.Equal((true, string.Empty, false), (gone.Deleted, gone.Body, gone.Edited));
            Assert.Null(gone.ReplyTo);
            Assert.Null(gone.MyReaction ?? gone.OtherReaction);
            Assert.Equal((null, true), (items[0].ReplyTo!.Body, items[0].ReplyTo!.Deleted));
        }

        await s.DeleteMessageAsync(Tenant, id, reply.Id, CancellationToken.None);
        var listed = (await s.ListAsync(Advertiser, null, CancellationToken.None)).Items.Single();
        Assert.Equal((null, true, false), (listed.LastMessage, listed.LastMessageDeleted, listed.LastMessageMine));

        foreach (var act in new Func<Task>[]
        {
            () => s.EditAsync(Advertiser, id, scam.Id, "x", CancellationToken.None),
            () => s.ReactAsync(Tenant, id, scam.Id, MessageReaction.Like, CancellationToken.None),
            () => s.SendAsync(Tenant, id, "x", scam.Id, CancellationToken.None),
        })
        {
            Assert.Equal("messaging.message_not_found", (await Assert.ThrowsAsync<MessagingDomainException>(act)).Code);
        }

        Assert.True(await s.ReportAsync(Tenant, id, null, ReportReason.Scam, null, false, CancellationToken.None));
        Assert.Equal("Pay first\n[deleted by the sender]", _store.Reports.Single().Evidence);
    }

    [Fact]
    public async Task Pinned_conversations_come_first_for_the_person_who_pinned_them_up_to_a_limit()
    {
        _options.NewConversationsPerDay = 10;
        _options.MaxPinnedConversations = 2;
        var s = Service();
        var ids = new List<Guid>();
        for (var i = 0; i < 4; i++)
        {
            var listing = Guid.NewGuid();
            _ports.Listings[listing] = _ports.Listings[ListingId];
            ids.Add((await s.StartAsync(Tenant, true, SubjectKind.Listing, listing, "Hello", CancellationToken.None)).Conversation.Id);
            _clock.Now = _clock.Now.AddMinutes(1);
        }

        await s.PinAsync(Tenant, ids[0], true, CancellationToken.None);
        await s.PinAsync(Tenant, ids[0], true, CancellationToken.None);
        await s.PinAsync(Tenant, ids[3], true, CancellationToken.None);
        Assert.Equal("messaging.pin_limit", (await Assert.ThrowsAsync<MessagingDomainException>(() => s.PinAsync(Tenant, ids[1], true, CancellationToken.None))).Code);
        Assert.Equal("messaging.not_found", (await Assert.ThrowsAsync<MessagingDomainException>(() => s.PinAsync(Guid.NewGuid(), ids[1], true, CancellationToken.None))).Code);

        // The pinned ones, then a full page of the others; the next page repeats nothing.
        _options.ConversationPageSize = 1;
        var first = await s.ListAsync(Tenant, null, CancellationToken.None);
        Assert.Equal([(ids[3], true), (ids[0], true), (ids[2], false)], first.Items.Select(c => (c.Id, c.Pinned)));
        var second = await s.ListAsync(Tenant, first.NextCursor, CancellationToken.None);
        Assert.Equal([ids[1]], second.Items.Select(c => c.Id));
        Assert.Null(second.NextCursor);

        // The advertiser sees nothing of it.
        _options.ConversationPageSize = 10;
        Assert.Equal([ids[3], ids[2], ids[1], ids[0]], (await s.ListAsync(Advertiser, null, CancellationToken.None)).Items.Select(c => c.Id));
        Assert.All((await s.ListAsync(Advertiser, null, CancellationToken.None)).Items, c => Assert.False(c.Pinned));

        // Removing it from the list takes the pin away; pinning brings it back.
        await s.HideAsync(Tenant, ids[0], CancellationToken.None);
        Assert.Equal([ids[3], ids[2], ids[1]], (await s.ListAsync(Tenant, null, CancellationToken.None)).Items.Select(c => c.Id));
        await s.PinAsync(Tenant, ids[0], true, CancellationToken.None);
        Assert.Equal([ids[3], ids[0], ids[2], ids[1]], (await s.ListAsync(Tenant, null, CancellationToken.None)).Items.Select(c => c.Id));
        await s.PinAsync(Tenant, ids[3], false, CancellationToken.None);
        Assert.Equal([ids[0], ids[3], ids[2], ids[1]], (await s.ListAsync(Tenant, null, CancellationToken.None)).Items.Select(c => c.Id));
    }

    [Fact]
    public async Task Stars_belong_to_one_person_are_listed_latest_first_and_go_with_the_message()
    {
        _options.StarredPageSize = 2;
        var s = Service();
        var start = await s.StartAsync(Tenant, true, SubjectKind.Listing, ListingId, "Hello", CancellationToken.None);
        var id = start.Conversation.Id;
        var (_, address) = await s.SendAsync(Advertiser, id, "Block 1, Example Road", null, CancellationToken.None);
        var (_, time) = await s.SendAsync(Advertiser, id, "Saturday at 3", null, CancellationToken.None);
        foreach (var message in new[] { time.Id, start.Message.Id, address.Id })
        {
            await s.StarAsync(Tenant, id, message, true, CancellationToken.None);
            _clock.Now = _clock.Now.AddMinutes(1);
        }

        await s.StarAsync(Tenant, id, time.Id, true, CancellationToken.None); // again: keeps its place
        var first = await s.StarredAsync(Tenant, null, CancellationToken.None);
        Assert.Equal([("Block 1, Example Road", false), ("Hello", true)], first.Items.Select(i => (i.Message.Body, i.Message.Mine)));
        Assert.All(first.Items, i => Assert.Equal(("starter", "Room near Bishan", true), (i.Role, i.TitleEn, i.Message.Starred)));
        var second = await s.StarredAsync(Tenant, first.NextCursor, CancellationToken.None);
        Assert.Equal("Saturday at 3", Assert.Single(second.Items).Message.Body);
        Assert.Null(second.NextCursor);

        // Nobody is told, and the advertiser sees nothing of it.
        Assert.Empty((await s.StarredAsync(Advertiser, null, CancellationToken.None)).Items);
        Assert.All((await s.GetMessagesAsync(Advertiser, id, null, CancellationToken.None))!.Items, m => Assert.False(m.Starred));
        Assert.Empty(_ports.LiveChanges);
        Assert.Equal("messaging.not_found", (await Assert.ThrowsAsync<MessagingDomainException>(() => s.StarAsync(Guid.NewGuid(), id, time.Id, true, CancellationToken.None))).Code);

        // Taken away, deleted for oneself, deleted by its sender: gone from the list, and not to be marked again.
        await s.StarAsync(Tenant, id, start.Message.Id, false, CancellationToken.None);
        await s.HideMessageAsync(Tenant, id, address.Id, CancellationToken.None);
        await s.DeleteMessageAsync(Advertiser, id, time.Id, CancellationToken.None);
        Assert.Empty((await s.StarredAsync(Tenant, null, CancellationToken.None)).Items);
        foreach (var gone in new[] { address.Id, time.Id })
        {
            Assert.Equal("messaging.message_not_found", (await Assert.ThrowsAsync<MessagingDomainException>(() => s.StarAsync(Tenant, id, gone, true, CancellationToken.None))).Code);
        }
    }

    private sealed class MutableClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakePorts : IMessagingSubjects, IMessagingBlocks, IMessagingMembers, IMessagingContacts, IMessagingLiveNotifier, IMessagingTextScreen
    {
        public bool IsOffensive(params string?[] texts) => texts.Any(t => t?.Contains("offensive", StringComparison.Ordinal) == true);

        public Dictionary<Guid, ListingSubject> Listings { get; } = [];

        public Dictionary<Guid, RequestSubject> Requests { get; } = [];

        public Dictionary<Guid, IReadOnlyList<ShownContact>> Contacts { get; } = [];

        /// <summary>(blocker, blocked).</summary>
        public HashSet<(Guid, Guid)> Blocks { get; } = [];

        public HashSet<Guid> Closing { get; } = [];

        public List<(Guid, Guid, Guid?)> BlockCalls { get; } = [];

        public List<(Guid, Guid)> LiveMessages { get; } = [];

        public List<(Guid, Guid, long)> LiveReads { get; } = [];

        public Task<ListingSubject?> FindLiveListingAsync(Guid listingId, CancellationToken cancellationToken) => Task.FromResult(Listings.GetValueOrDefault(listingId));

        public Task<RequestSubject?> FindActiveRequestAsync(Guid requestId, CancellationToken cancellationToken) => Task.FromResult(Requests.GetValueOrDefault(requestId));

        public Task<bool> IsBlockedEitherWayAsync(Guid userId, Guid otherId, CancellationToken cancellationToken) =>
            Task.FromResult(Blocks.Contains((userId, otherId)) || Blocks.Contains((otherId, userId)));

        public Task BlockAsync(Guid userId, Guid otherId, Guid? sourceListingId, CancellationToken cancellationToken)
        {
            BlockCalls.Add((userId, otherId, sourceListingId));
            Blocks.Add((userId, otherId));
            return Task.CompletedTask;
        }

        public Task<bool> IsClosingAccountAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult(Closing.Contains(userId));

        public Task<IReadOnlyList<ShownContact>> ShownContactsAsync(Guid advertiserId, CancellationToken cancellationToken) =>
            Task.FromResult(Contacts.GetValueOrDefault(advertiserId) ?? []);

        public Task MessageAsync(Guid senderId, Guid recipientId, Message message, Message? replyTo, CancellationToken cancellationToken)
        {
            LiveMessages.Add((senderId, recipientId));
            return Task.CompletedTask;
        }

        public List<(Guid, Guid, MessageReaction?)> LiveReactions { get; } = [];

        public List<(Guid, Guid)> LiveHidden { get; } = [];

        public List<(Guid, Guid, Guid)> LiveChanges { get; } = [];

        public Task ChangedAsync(Guid senderId, Guid recipientId, Message message, Message? replyTo, CancellationToken cancellationToken)
        {
            LiveChanges.Add((senderId, recipientId, message.Id));
            return Task.CompletedTask;
        }

        public Task ReactionAsync(Guid userId, Guid otherId, Message message, CancellationToken cancellationToken)
        {
            LiveReactions.Add((userId, otherId, message.ReactionOf(userId)));
            return Task.CompletedTask;
        }

        public Task HiddenAsync(Guid userId, Guid conversationId, Guid messageId, CancellationToken cancellationToken)
        {
            LiveHidden.Add((userId, messageId));
            return Task.CompletedTask;
        }

        public Task ReadAsync(Guid recipientId, Guid conversationId, long seq, CancellationToken cancellationToken)
        {
            LiveReads.Add((recipientId, conversationId, seq));
            return Task.CompletedTask;
        }
    }

    /// <summary>Repository and unit of work in memory; changes made inside a failed unit are not undone (tests avoid relying on that).</summary>
    private sealed class InMemoryMessaging : IMessagingRepository, IMessagingUnitOfWork
    {
        public List<Conversation> Conversations { get; } = [];

        public List<Message> Messages { get; } = [];

        public List<MessageEdit> Edits { get; } = [];

        public List<ConversationReport> Reports { get; } = [];

        public List<ContactReveal> Reveals { get; } = [];

        public List<MessagingOutboxMessage> Outbox { get; } = [];

        private readonly List<object> _pending = [];

        public async Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
        {
            _pending.Clear();
            var result = await work(cancellationToken);
            foreach (var item in _pending)
            {
                switch (item)
                {
                    case Conversation c: Conversations.Add(c); break;
                    case Message m: Messages.Add(m); break;
                    case MessageEdit e: Edits.Add(e); break;
                    case ConversationReport r: Reports.Add(r); break;
                    case ContactReveal v: Reveals.Add(v); break;
                    case MessagingOutboxMessage o: Outbox.Add(o); break;
                }
            }

            _pending.Clear();
            return result;
        }

        public Task<Conversation?> FindConversationAsync(Guid id, bool lockForUpdate, CancellationToken cancellationToken) =>
            Task.FromResult(Conversations.SingleOrDefault(c => c.Id == id));

        public Task<Conversation?> FindBySubjectAsync(SubjectKind kind, Guid subjectId, Guid starterId, CancellationToken cancellationToken) =>
            Task.FromResult(Conversations.SingleOrDefault(c => c.SubjectKind == kind && c.SubjectId == subjectId && c.StarterId == starterId));

        public Task<IReadOnlyList<Conversation>> ListConversationsAsync(Guid userId, DateTimeOffset? beforeAt, Guid? beforeId, int limit, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Conversation>>([.. Conversations
                .Where(c => c.Involves(userId) && !c.IsHiddenFor(userId) && !c.IsPinnedFor(userId))
                .Where(c => beforeAt is null || c.LastMessageAt < beforeAt || (c.LastMessageAt == beforeAt && c.Id.CompareTo(beforeId!.Value) < 0))
                .OrderByDescending(c => c.LastMessageAt).ThenByDescending(c => c.Id).Take(limit)]);

        public Task<IReadOnlyList<Conversation>> ListPinnedAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Conversation>>([.. Conversations.Where(c => c.Involves(userId) && c.IsPinnedFor(userId)).OrderByDescending(c => c.LastMessageAt)]);

        public Task<IReadOnlyList<StarredRecord>> StarredAsync(Guid userId, DateTimeOffset? beforeAt, Guid? beforeId, int limit, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<StarredRecord>>([.. Messages.Where(m => m.StarredAtOf(userId) is { } at && (beforeAt is null || at < beforeAt))
                .Select(m => new StarredRecord(Conversations.Single(c => c.Id == m.ConversationId), m))
                .Where(s => s.Conversation.Involves(userId)).OrderByDescending(s => s.Message.StarredAtOf(userId)).Take(limit)]);

        public Task<IReadOnlyList<Conversation>> ListConversationsWithAsync(Guid userId, IReadOnlyCollection<Guid> otherIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Conversation>>([.. Conversations
                .Where(c => c.Involves(userId) && otherIds.Contains(c.OtherThan(userId)))
                .OrderByDescending(c => c.LastMessageAt).ThenByDescending(c => c.Id)]);

        public Task<IReadOnlyDictionary<Guid, Message>> LastMessagesAsync(Guid viewerId, IReadOnlyCollection<Guid> conversationIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, Message>>(Messages.Where(m => conversationIds.Contains(m.ConversationId) && !m.IsHiddenFor(viewerId))
                .GroupBy(m => m.ConversationId).ToDictionary(g => g.Key, g => g.MaxBy(m => m.Seq)!));

        public Task<IReadOnlyDictionary<long, Message>> MessagesAtAsync(Guid conversationId, IReadOnlyCollection<long> seqs, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<long, Message>>(Messages.Where(m => m.ConversationId == conversationId && seqs.Contains(m.Seq)).ToDictionary(m => m.Seq));

        public Task<IReadOnlyList<Message>> MessagesAsync(Guid viewerId, Guid conversationId, long? beforeSeq, int limit, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Message>>([.. Messages.Where(m => m.ConversationId == conversationId && !m.IsHiddenFor(viewerId) && (beforeSeq is null || m.Seq < beforeSeq)).OrderByDescending(m => m.Seq).Take(limit)]);

        public Task<Message?> FindMessageAsync(Guid conversationId, Guid messageId, bool forUpdate, CancellationToken cancellationToken) =>
            Task.FromResult(Messages.SingleOrDefault(m => m.ConversationId == conversationId && m.Id == messageId));

        public Task<IReadOnlyList<Message>> LatestFromAsync(Guid conversationId, Guid senderId, int limit, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Message>>([.. Messages.Where(m => m.ConversationId == conversationId && m.SenderId == senderId).OrderByDescending(m => m.Seq).Take(limit)]);

        public Task<int> CountStartedSinceAsync(Guid starterId, DateTimeOffset since, CancellationToken cancellationToken) =>
            Task.FromResult(Conversations.Count(c => c.StarterId == starterId && c.CreatedAt > since));

        public Task<long> UnreadTotalAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult(Conversations.Where(c => c.Involves(userId)).Sum(c => c.UnreadFor(userId)));

        public Task<ContactReveal?> FindRevealAsync(Guid userId, Guid listingId, CancellationToken cancellationToken) =>
            Task.FromResult(Reveals.SingleOrDefault(r => r.UserId == userId && r.ListingId == listingId));

        public Task<int> CountRevealsSinceAsync(Guid userId, DateTimeOffset since, CancellationToken cancellationToken) =>
            Task.FromResult(Reveals.Count(r => r.UserId == userId && r.RevealedAt > since));

        public Task<bool> HasReportAsync(Guid reporterId, Guid conversationId, Guid? messageId, CancellationToken cancellationToken) =>
            Task.FromResult(Reports.Any(r => r.ReporterId == reporterId && r.ConversationId == conversationId && r.MessageId == messageId));

        public Task<int> CountReportsSinceAsync(Guid reporterId, DateTimeOffset since, CancellationToken cancellationToken) =>
            Task.FromResult(Reports.Count(r => r.ReporterId == reporterId && r.CreatedAt > since));

        public Task<IReadOnlyList<ReportRecord>> FindReportsAsync(IReadOnlyCollection<Guid> reportIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ReportRecord>>([.. Reports.Where(r => reportIds.Contains(r.Id)).Select(r =>
            {
                var c = Conversations.FirstOrDefault(x => x.Id == r.ConversationId);
                return new ReportRecord(r.Id, r.ConversationId, r.ReporterId, r.ReportedUserId, r.MessageId, r.Reason, r.Details, r.Evidence, r.CreatedAt, c?.SubjectKind, c?.SubjectId, c?.TitleEn, c?.TitleMy);
            })]);

        public Task LockUserAsync(Guid userId, CancellationToken cancellationToken) => Task.CompletedTask;

        public void AddConversation(Conversation conversation) => _pending.Add(conversation);

        public void AddMessage(Message message) => _pending.Add(message);

        public void AddEdit(MessageEdit edit) => _pending.Add(edit);

        public Task<ILookup<Guid, MessageEdit>> EditsAsync(IReadOnlyCollection<Guid> messageIds, CancellationToken cancellationToken) =>
            Task.FromResult(Edits.Where(e => messageIds.Contains(e.MessageId)).OrderBy(e => e.Number).ToLookup(e => e.MessageId));

        public void AddReport(ConversationReport report) => _pending.Add(report);

        public void AddReveal(ContactReveal reveal) => _pending.Add(reveal);

        public void AddOutbox(MessagingOutboxMessage message) => _pending.Add(message);

        public Task RemoveAllOfAsync(Guid userId, CancellationToken cancellationToken)
        {
            var ids = Conversations.Where(c => c.Involves(userId)).Select(c => c.Id).ToHashSet();
            Conversations.RemoveAll(c => ids.Contains(c.Id));
            Messages.RemoveAll(m => ids.Contains(m.ConversationId));
            return Task.CompletedTask;
        }
    }
}
