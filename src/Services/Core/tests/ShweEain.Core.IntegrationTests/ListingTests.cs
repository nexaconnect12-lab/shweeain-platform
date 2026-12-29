using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using ShweEain.Listing.Application;
using ShweEain.Listing.Domain;

namespace ShweEain.Core.IntegrationTests;

/// <summary>
/// Listing use cases end to end against PostGIS, running as the Core runtime role. Each test uses its own synthetic
/// advertiser, so tests do not see each other's listings. Approved rules are synthetic test rules inserted here; the
/// seeded rules are pending legal review and must not be enforced.
/// </summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class ListingTests(DatabaseFixture db)
{
    private static readonly AdvertiserStanding Owner = new(AdvertiserType.Owner, false, false, true);

    [Fact]
    public async Task Publish_writes_listing_history_and_outbox_in_one_transaction()
    {
        using var host = db.CreateModuleHost("shweeain_core");
        var (advertiser, property) = await CreatePropertyAsync(host, "990002", Details(PropertyType.Condo), rooms: 2);
        var listingId = await DraftAsync(host, advertiser, property.PropertyId, Offer(property.RoomIds[0], max: 1));
        await RunAsync(host, s => s.SubmitAsync(advertiser, listingId, Owner, CancellationToken.None));

        Assert.Equal("active", await db.ScalarAsync<string>("shweeain_core", $"SELECT state FROM listing.listing WHERE id = '{listingId}'"));
        Assert.Equal(1L, await db.ScalarAsync<long>("shweeain_core", $"SELECT count(*) FROM listing.listing_publication WHERE listing_id = '{listingId}' AND kind = 'published'"));
        Assert.Equal(1L, await db.ScalarAsync<long>("shweeain_core", $"SELECT count(*) FROM listing.rental_offer WHERE listing_id = '{listingId}' AND cardinality(room_ids) = 1"));

        var payload = await db.ScalarAsync<string>("shweeain_core", $"SELECT payload::text FROM listing.outbox WHERE aggregate_id = '{listingId}' AND event_type = 'listing.published'");
        using var json = JsonDocument.Parse(payload);
        var root = json.RootElement;
        Assert.Equal("normal", root.GetProperty("priority").GetString());
        Assert.Equal(2, root.GetProperty("aggregateVersion").GetInt64()); // draft saved as v1, published as v2
        var data = root.GetProperty("data").GetProperty("snapshot");
        Assert.Equal("active", data.GetProperty("state").GetString());
        Assert.Equal("per_room", data.GetProperty("price").GetProperty("basis").GetString());
        Assert.Equal(JsonValueKind.Null, data.GetProperty("utilitiesAmount").ValueKind);
        Assert.Equal("990002", data.GetProperty("postalCode").GetString());
        Assert.Equal("Synthetic Cedar Road", await db.ScalarAsync<string>("shweeain_core", $"SELECT street FROM listing.property WHERE id = '{property.PropertyId}'"));
    }

    [Fact]
    public async Task Unknown_postal_code_and_wrong_currency_are_refused()
    {
        using var host = db.CreateModuleHost("shweeain_core");
        var advertiser = Guid.CreateVersion7();
        var noPostal = await Assert.ThrowsAsync<ListingDomainException>(() => RunAsync(host, s =>
            s.CreatePropertyAsync(new CreatePropertyCommand(advertiser, "SG", "999999", Details(PropertyType.Condo), [Room()]), CancellationToken.None)));
        Assert.Equal("listing.postal_code_not_found", noPostal.Code);

        var (_, property) = await CreatePropertyAsync(host, "990003", Details(PropertyType.Condo), rooms: 1, advertiser: advertiser);
        var currency = await Assert.ThrowsAsync<ListingDomainException>(() => DraftAsync(host, advertiser, property.PropertyId, Offer(property.RoomIds[0]) with { Currency = "USD" }));
        Assert.Equal("listing.currency_invalid", currency.Code);
    }

    [Fact]
    public async Task Another_advertisers_listing_is_not_found()
    {
        using var host = db.CreateModuleHost("shweeain_core");
        var (advertiser, property) = await CreatePropertyAsync(host, "990001", Details(PropertyType.Condo), rooms: 1);
        var listingId = await DraftAsync(host, advertiser, property.PropertyId, Offer(property.RoomIds[0]));

        var ex = await Assert.ThrowsAsync<ListingDomainException>(() => RunAsync(host, s => s.SubmitAsync(Guid.CreateVersion7(), listingId, Owner, CancellationToken.None)));
        Assert.Equal("listing.not_found", ex.Code);
    }

    [Fact]
    public async Task Inv02_a_second_live_listing_for_the_same_offer_is_refused_by_the_service_and_the_index()
    {
        using var host = db.CreateModuleHost("shweeain_core");
        var (advertiser, property) = await CreatePropertyAsync(host, "990004", Details(PropertyType.Apartment), rooms: 1);
        var first = await DraftAsync(host, advertiser, property.PropertyId, Offer(property.RoomIds[0]));
        var second = await DraftAsync(host, advertiser, property.PropertyId, Offer(property.RoomIds[0]));
        await RunAsync(host, s => s.SubmitAsync(advertiser, first, Owner, CancellationToken.None));

        var ex = await Assert.ThrowsAsync<ListingDomainException>(() => RunAsync(host, s => s.SubmitAsync(advertiser, second, Owner, CancellationToken.None)));
        Assert.Equal("listing.offer_already_live", ex.Code);

        var sql = await Assert.ThrowsAsync<PostgresException>(() => db.ExecuteAsync("shweeain_core",
            $"UPDATE listing.listing SET state = 'paused', published_at = now(), expires_at = now() WHERE id = '{second}'"));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, sql.SqlState);
        Assert.Equal("ux_listing_live_offer_key", sql.ConstraintName);
    }

    [Fact]
    public async Task Inv02_concurrent_submits_for_one_offer_publish_exactly_one()
    {
        using var host = db.CreateModuleHost("shweeain_core");
        var (advertiser, property) = await CreatePropertyAsync(host, "990005", Details(PropertyType.Apartment), rooms: 1);
        var a = await DraftAsync(host, advertiser, property.PropertyId, Offer(property.RoomIds[0]));
        var b = await DraftAsync(host, advertiser, property.PropertyId, Offer(property.RoomIds[0]));

        var results = await Task.WhenAll(
            Capture(RunAsync(host, s => s.SubmitAsync(advertiser, a, Owner, CancellationToken.None))),
            Capture(RunAsync(host, s => s.SubmitAsync(advertiser, b, Owner, CancellationToken.None))));

        Assert.Single(results, r => r is null);
        Assert.Equal("listing.offer_already_live", Assert.Single(results, r => r is not null)!.Code);
    }

    [Fact]
    public async Task Inv06_live_offers_and_other_occupants_are_checked_against_an_approved_rule()
    {
        await InsertApprovedRuleAsync("TEST-SHOPHOUSE-MAX-OCC", "max_occupancy", "shophouse", null, 4);
        using var host = db.CreateModuleHost("shweeain_core");
        var (advertiser, property) = await CreatePropertyAsync(host, "990005", Details(PropertyType.Shophouse, otherOccupants: 1), rooms: 2, roomMax: 3);
        var a = await DraftAsync(host, advertiser, property.PropertyId, Offer(property.RoomIds[0], max: 2));
        var b = await DraftAsync(host, advertiser, property.PropertyId, Offer(property.RoomIds[1], max: 2));
        await RunAsync(host, s => s.SubmitAsync(advertiser, a, Owner, CancellationToken.None));

        var ex = await Assert.ThrowsAsync<ListingDomainException>(() => RunAsync(host, s => s.SubmitAsync(advertiser, b, Owner, CancellationToken.None)));
        Assert.Contains(ex.Violations, v => v.Code == "listing.occupancy_cap_exceeded");

        // Pausing still counts as live; marking the first one rented frees the places.
        await RunAsync(host, s => s.MarkRentedAsync(advertiser, a, CancellationToken.None));
        await RunAsync(host, s => s.SubmitAsync(advertiser, b, Owner, CancellationToken.None));
    }

    [Fact]
    public async Task Inv06_concurrent_publishes_of_one_property_are_serialised()
    {
        await InsertApprovedRuleAsync("TEST-OTHER-MAX-OCC", "max_occupancy", "other", null, 4);
        using var host = db.CreateModuleHost("shweeain_core");
        var (advertiser, property) = await CreatePropertyAsync(host, "990001", Details(PropertyType.Other, otherOccupants: 0), rooms: 2, roomMax: 3);
        var a = await DraftAsync(host, advertiser, property.PropertyId, Offer(property.RoomIds[0], max: 3));
        var b = await DraftAsync(host, advertiser, property.PropertyId, Offer(property.RoomIds[1], max: 3));

        var results = await Task.WhenAll(
            Capture(RunAsync(host, s => s.SubmitAsync(advertiser, a, Owner, CancellationToken.None))),
            Capture(RunAsync(host, s => s.SubmitAsync(advertiser, b, Owner, CancellationToken.None))));

        Assert.Single(results, r => r is null);
        Assert.Contains(Assert.Single(results, r => r is not null)!.Violations, v => v.Code == "listing.occupancy_cap_exceeded");
        Assert.Equal(1L, await db.ScalarAsync<long>("shweeain_core", $"SELECT count(*) FROM listing.listing WHERE property_id = '{property.PropertyId}' AND state = 'active'"));
    }

    [Fact]
    public async Task Seeded_rules_pending_legal_review_are_not_enforced_but_flag_the_listing()
    {
        using var host = db.CreateModuleHost("shweeain_core");
        var (advertiser, property) = await CreatePropertyAsync(host, "990003", Details(PropertyType.Condo, otherOccupants: 9), rooms: 1, roomMax: 3);
        var listingId = await DraftAsync(host, advertiser, property.PropertyId, Offer(property.RoomIds[0], max: 3));
        await RunAsync(host, s => s.SubmitAsync(advertiser, listingId, Owner, CancellationToken.None));

        Assert.Equal("{occupancy_rule_missing}", await db.ScalarAsync<string>("shweeain_core", $"SELECT review_flags::text FROM listing.listing WHERE id = '{listingId}'"));
    }

    [Fact]
    public async Task Inv07_hdb_rules_owner_staying_answered_and_minimum_lease_from_an_approved_rule()
    {
        await InsertApprovedRuleAsync("TEST-HDB-3RM-MIN-LEASE", "min_lease_months", "hdb", "three_room", 6);
        using var host = db.CreateModuleHost("shweeain_core");

        var (advertiser, unanswered) = await CreatePropertyAsync(host, "990002", Details(PropertyType.Hdb, FlatType.ThreeRoom, YesNoUnknown.Unknown), rooms: 1);
        var a = await DraftAsync(host, advertiser, unanswered.PropertyId, Offer(unanswered.RoomIds[0], minLease: 6));
        var noAnswer = await Assert.ThrowsAsync<ListingDomainException>(() => RunAsync(host, s => s.SubmitAsync(advertiser, a, Owner, CancellationToken.None)));
        Assert.Contains(noAnswer.Violations, v => v.Code == "listing.owner_staying_required");

        // The owner lives elsewhere: allowed (owner, 2026-12-30).
        var (_, staying) = await CreatePropertyAsync(host, "990002", Details(PropertyType.Hdb, FlatType.ThreeRoom, YesNoUnknown.No), rooms: 1, advertiser: advertiser);
        var shortLease = await DraftAsync(host, advertiser, staying.PropertyId, Offer(staying.RoomIds[0], minLease: 3, maxLease: 12));
        var tooShort = await Assert.ThrowsAsync<ListingDomainException>(() => RunAsync(host, s => s.SubmitAsync(advertiser, shortLease, Owner, CancellationToken.None)));
        Assert.Contains(tooShort.Violations, v => v.Code == "listing.min_lease_too_short");

        await RunAsync(host, s => s.ChangeOfferAsync(advertiser, shortLease, Offer(staying.RoomIds[0], minLease: 6, maxLease: 12), CancellationToken.None));
        await RunAsync(host, s => s.SubmitAsync(advertiser, shortLease, Owner, CancellationToken.None));
    }

    [Fact]
    public async Task Inv04_and_inv05_expiry_repost_and_cooldown_follow_configuration()
    {
        var clock = new ManualClock(DatabaseFixture.Now);
        using var host = db.CreateModuleHost("shweeain_core", clock: clock);
        var (advertiser, property) = await CreatePropertyAsync(host, "990004", Details(PropertyType.Condo), rooms: 1);
        var listingId = await DraftAsync(host, advertiser, property.PropertyId, Offer(property.RoomIds[0]));
        await RunAsync(host, s => s.SubmitAsync(advertiser, listingId, Owner, CancellationToken.None));

        var repost = new RepostCommand(950m, "SGD", PriceBasis.PerRoom, new DateOnly(2027, 2, 1));
        clock.Advance(TimeSpan.FromHours(23));
        var early = await Assert.ThrowsAsync<ListingDomainException>(() => RunAsync(host, s => s.RepostAsync(advertiser, listingId, repost, Owner, CancellationToken.None)));
        Assert.Equal("listing.repost_cooldown", early.Code);

        clock.Advance(TimeSpan.FromDays(30));
        await RunAsync(host, s => s.ExpireDueAsync(CancellationToken.None));
        Assert.Equal("expired", await db.ScalarAsync<string>("shweeain_core", $"SELECT state FROM listing.listing WHERE id = '{listingId}'"));
        Assert.Equal("visibility", await db.ScalarAsync<string>("shweeain_core", $"SELECT priority FROM listing.outbox WHERE aggregate_id = '{listingId}' AND event_type = 'listing.expired'"));

        await RunAsync(host, s => s.RepostAsync(advertiser, listingId, repost, Owner, CancellationToken.None));
        Assert.Equal("active", await db.ScalarAsync<string>("shweeain_core", $"SELECT state FROM listing.listing WHERE id = '{listingId}'"));
        Assert.Equal(1, await db.ScalarAsync<int>("shweeain_core", $"SELECT repost_count FROM listing.listing WHERE id = '{listingId}'"));
        Assert.Equal(950m, await db.ScalarAsync<decimal>("shweeain_core", $"SELECT price_amount FROM listing.listing_repost WHERE listing_id = '{listingId}'"));
        Assert.Equal(4L, await db.ScalarAsync<long>("shweeain_core", $"SELECT version FROM listing.listing WHERE id = '{listingId}'"));
    }

    [Fact]
    public async Task Stale_writes_are_rejected_by_the_version_column()
    {
        using var host = db.CreateModuleHost("shweeain_core");
        var (advertiser, property) = await CreatePropertyAsync(host, "990005", Details(PropertyType.Condo), rooms: 1);
        var listingId = await DraftAsync(host, advertiser, property.PropertyId, Offer(property.RoomIds[0]));
        await RunAsync(host, s => s.SubmitAsync(advertiser, listingId, Owner, CancellationToken.None));

        // Simulate another writer committing between this command's read and write.
        await using var scope = host.Services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IListingRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IListingUnitOfWork>();
        var ex = await Assert.ThrowsAsync<ListingDomainException>(() => unitOfWork.ExecuteAsync(async ct =>
        {
            var listing = (await repository.FindListingAsync(listingId, ct))!;
            await db.ExecuteAsync("shweeain_core", $"UPDATE listing.listing SET version = version + 1 WHERE id = '{listingId}'");
            listing.Pause(DatabaseFixture.Now);
            return true;
        }, CancellationToken.None));
        Assert.Equal("listing.concurrent_change", ex.Code);
    }

    [Fact]
    public async Task Deleting_a_published_listing_cannot_cascade_away_its_history()
    {
        using var host = db.CreateModuleHost("shweeain_core");
        var (advertiser, property) = await CreatePropertyAsync(host, "990003", Details(PropertyType.Condo), rooms: 1);
        var listingId = await DraftAsync(host, advertiser, property.PropertyId, Offer(property.RoomIds[0]));
        await RunAsync(host, s => s.SubmitAsync(advertiser, listingId, Owner, CancellationToken.None));

        var ex = await Assert.ThrowsAsync<PostgresException>(() => db.ExecuteAsync("shweeain_core", $"DELETE FROM listing.listing WHERE id = '{listingId}'"));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, ex.SqlState);
        Assert.Equal(1L, await db.ScalarAsync<long>("shweeain_core", $"SELECT count(*) FROM listing.listing_publication WHERE listing_id = '{listingId}'"));
    }

    [Fact]
    public async Task Drafts_can_be_deleted_and_moderators_remove_with_a_reason_code()
    {
        using var host = db.CreateModuleHost("shweeain_core");
        var (advertiser, property) = await CreatePropertyAsync(host, "990004", Details(PropertyType.Condo), rooms: 2);
        var draft = await DraftAsync(host, advertiser, property.PropertyId, Offer(property.RoomIds[0]));
        await RunAsync(host, s => s.DeleteDraftAsync(advertiser, draft, CancellationToken.None));
        Assert.Equal(0L, await db.ScalarAsync<long>("shweeain_core", $"SELECT count(*) FROM listing.listing WHERE id = '{draft}'"));

        var live = await DraftAsync(host, advertiser, property.PropertyId, Offer(property.RoomIds[1]));
        await RunAsync(host, s => s.SubmitAsync(advertiser, live, Owner, CancellationToken.None));
        await using (var scope = host.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ListingModerationService>().RemoveAsync(live, "moderation.spam", CancellationToken.None);
        }

        Assert.Equal("removed", await db.ScalarAsync<string>("shweeain_core", $"SELECT state FROM listing.listing WHERE id = '{live}'"));
        Assert.Equal("moderation.spam", await db.ScalarAsync<string>("shweeain_core", $"SELECT payload->'data'->>'reasonCode' FROM listing.outbox WHERE aggregate_id = '{live}' AND event_type = 'listing.removed'"));
    }

    [Theory]
    [InlineData("INSERT INTO listing.__ef_migrations_history VALUES ('x', 'y')")]
    [InlineData("UPDATE listing.listing_publication SET at = now()")]
    [InlineData("DELETE FROM listing.listing_repost")]
    [InlineData("UPDATE listing.listing_history SET at = now()")]
    [InlineData("DELETE FROM listing.listing_history")]
    [InlineData("TRUNCATE listing.listing_daily_stat")]
    [InlineData("TRUNCATE listing.outbox")]
    [InlineData("UPDATE reference.amenity SET icon_key = icon_key")]
    [InlineData("UPDATE reference.lifestyle_option SET is_active = false")]
    [InlineData("UPDATE wanted.__ef_migrations_history SET \"ProductVersion\" = 'x'")]
    [InlineData("TRUNCATE wanted.wanted_ad")]
    [InlineData("INSERT INTO reference.regulatory_rule (key, country_code, kind, property_type, value, effective_from, source_url, review_status) VALUES ('X-Y', 'SG', 'max_occupancy', 'hdb', 1, '2026-01-01', 'https://example.invalid', 'pending')")]
    public async Task Core_role_cannot_change_history_migrations_or_reference_data(string sql)
    {
        var ex = await Assert.ThrowsAsync<PostgresException>(() => db.ExecuteAsync("shweeain_core", sql));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
    }

    [Fact]
    public async Task Reference_seed_is_imported_and_reimport_changes_nothing()
    {
        Assert.Equal(15L, await db.ScalarAsync<long>("shweeain_core", "SELECT count(*) FROM reference.amenity WHERE key NOT LIKE 'it%'"));
        Assert.Equal(10L, await db.ScalarAsync<long>("shweeain_core", "SELECT count(*) FROM reference.lifestyle_option WHERE is_active"));
        Assert.Equal(0L, await db.ScalarAsync<long>("shweeain_core", "SELECT count(*) FROM reference.regulatory_rule WHERE key LIKE 'SG-%' AND review_status <> 'pending'"));

        using var owner = db.CreateModuleHost("shweeain_migrator", "shweeain_owner");
        var (dataset, checksum) = await ShweEain.Reference.Infrastructure.ReferenceDatasetFile.ReadAsync(DatabaseFixture.ReferenceDatasetPath, CancellationToken.None);
        await using var scope = owner.Services.CreateAsyncScope();
        var again = await scope.ServiceProvider.GetRequiredService<ShweEain.Reference.Application.IReferenceDatasetImporter>().ImportAsync(dataset, checksum, CancellationToken.None);
        Assert.NotEqual(db.InitialReferenceImport.Status, again.Status);
        Assert.Equal(0, again.Amenities.Added + again.Amenities.Updated);
        Assert.Equal(0, again.LifestyleOptions?.Added + again.LifestyleOptions?.Updated);
    }

    internal static PropertyDetails Details(PropertyType type, FlatType? flat = null, YesNoUnknown ownerStaying = YesNoUnknown.No, int? otherOccupants = 0) =>
        new(type, flat ?? (type == PropertyType.Hdb ? FlatType.FourRoom : FlatType.NotApplicable), Known.Of(80m), ownerStaying, Known.From(otherOccupants));

    internal static RoomDetails Room(int max = 2) => new(RoomType.Common, BathroomType.Shared, BedType.Single, Furnishing.Partial, Known.Of(max));

    internal static OfferInput Offer(Guid roomId, int max = 1, int? minLease = 6, int? maxLease = 12) =>
        new(Arrangement.WholeRoom, [roomId], 900m, "SGD", PriceBasis.PerRoom,
            DepositTerms.Required(null, 1m), AgentFeeTerms.NoFee, UtilitiesTerms.Unknown,
            new Occupancy(Known.Of(max), Known.Of(0)), new LeaseTerms(new DateOnly(2027, 1, 1), Known.From(minLease), Known.From(maxLease)),
            HouseRules.Unknown, []);

    internal static async Task<(Guid Advertiser, CreatedProperty Property)> CreatePropertyAsync(
        IHost host, string postalCode, PropertyDetails details, int rooms, int roomMax = 2, Guid? advertiser = null)
    {
        var owner = advertiser ?? Guid.CreateVersion7();
        var created = await RunAsync(host, s => s.CreatePropertyAsync(
            new CreatePropertyCommand(owner, "SG", postalCode, details, [.. Enumerable.Range(0, rooms).Select(_ => Room(roomMax))]), CancellationToken.None));
        return (owner, created);
    }

    internal static Task<Guid> DraftAsync(IHost host, Guid advertiser, Guid propertyId, OfferInput offer) =>
        RunAsync(host, s => s.CreateDraftAsync(new CreateDraftCommand(advertiser, propertyId, offer, new ListingText(null, "Synthetic room", null, null), [ContactChannel.InAppChat]), CancellationToken.None));

    internal static async Task<T> RunAsync<T>(IHost host, Func<ListingService, Task<T>> action)
    {
        await using var scope = host.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<ListingService>());
    }

    internal static async Task RunAsync(IHost host, Func<ListingService, Task> action)
    {
        await using var scope = host.Services.CreateAsyncScope();
        await action(scope.ServiceProvider.GetRequiredService<ListingService>());
    }

    private static async Task<ListingDomainException?> Capture(Task task)
    {
        try
        {
            await task;
            return null;
        }
        catch (ListingDomainException ex)
        {
            return ex;
        }
    }

    private Task InsertApprovedRuleAsync(string key, string kind, string propertyType, string? flatType, int value) =>
        db.ExecuteAsync("shweeain_migrator", $"""
            INSERT INTO reference.regulatory_rule (key, country_code, kind, property_type, flat_type, value, effective_from, source_url, reviewed_on, review_status)
            VALUES ('{key}', 'SG', '{kind}', '{propertyType}', {(flatType is null ? "NULL" : $"'{flatType}'")}, {value}, '2026-01-01', 'https://example.invalid/test-rule', '2026-01-01', 'approved')
            ON CONFLICT (key) DO NOTHING
            """, "shweeain_owner");
}

public sealed class ManualClock(DateTimeOffset now) : TimeProvider
{
    private DateTimeOffset _now = now;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}
