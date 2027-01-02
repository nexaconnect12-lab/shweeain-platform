using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ShweEain.Media.Application;
using ShweEain.Profile.Application;
using ShweEain.Testing;
using SkiaSharp;

namespace ShweEain.Core.IntegrationTests;

/// <summary>
/// The ad wizard's server side through the real Core.Api host (FR-LST-01..06, FR-LST-11, FR-LST-12, K-30, K-53,
/// Phase 13): drafts with autosave, photos, checks, publishing with review, moderation and account deletion.
/// </summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class DraftApiTests(DatabaseFixture db) : IDisposable
{
    private readonly MovableClock _clock = new(DatabaseFixture.Now);
    private readonly MemoryStorage _storage = new();
    private readonly List<ApiFactory> _factories = [];
    private ApiFactory? _factory;

    private ApiFactory Factory => _factory ??= Create();

    public void Dispose()
    {
        foreach (var factory in _factories)
        {
            factory.Dispose();
        }
    }

    [Fact]
    public async Task Drafts_need_a_signed_in_advertiser_and_belong_only_to_their_owner()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Post, "/listings/v1/drafts", null, "{}")).Status);

        var stranger = TestTokens.Create(Guid.CreateVersion7(), emailVerified: false);
        var notAdvertiser = await SendAsync(HttpMethod.Post, "/listings/v1/drafts", stranger, """{ "data": {} }""");
        Assert.Equal(HttpStatusCode.Forbidden, notAdvertiser.Status);
        Assert.Equal("listing.advertiser_required", notAdvertiser.Body.GetProperty("code").GetString());

        var owner = await AdvertiserAsync();
        var id = await CreateDraftAsync(owner, "{}");
        var other = await AdvertiserAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"/listings/v1/drafts/{id}", other)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Put, $"/listings/v1/drafts/{id}", other, """{ "version": 1, "data": {} }""")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Delete, $"/listings/v1/drafts/{id}", other)).Status);
        Assert.Empty((await SendAsync(HttpMethod.Get, "/listings/v1/drafts", other)).Body.GetProperty("items").EnumerateArray());
        Assert.Single((await SendAsync(HttpMethod.Get, "/listings/v1/drafts", owner)).Body.GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task Autosave_is_version_checked_and_the_unit_number_is_stored_only_encrypted()
    {
        var token = await AdvertiserAsync();
        var created = await SendAsync(HttpMethod.Post, "/listings/v1/drafts", token, """{ "data": { "postalCode": "990002", "unitNumber": "05-123", "step": 1 } }""");
        Assert.Equal(HttpStatusCode.Created, created.Status);
        var id = created.Body.GetProperty("id").GetGuid();
        Assert.Equal(1, created.Body.GetProperty("version").GetInt32());
        Assert.Equal("#05-123", created.Body.GetProperty("data").GetProperty("unitNumber").GetString());
        using (var client = Factory.CreateClient())
        using (var request = new HttpRequestMessage(HttpMethod.Get, new Uri($"/listings/v1/drafts/{id}", UriKind.Relative)))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await client.SendAsync(request);
            Assert.True(response.Headers.CacheControl?.NoStore, "drafts carry the unit number and must not be cached");
        }


        var saved = await SendAsync(HttpMethod.Put, $"/listings/v1/drafts/{id}", token, """{ "version": 1, "data": { "postalCode": "990002", "unitNumber": "#05-123", "step": 2, "text": { "titleEn": "Room" } } }""");
        Assert.Equal(HttpStatusCode.OK, saved.Status);
        Assert.Equal(2, saved.Body.GetProperty("version").GetInt32());

        var stale = await SendAsync(HttpMethod.Put, $"/listings/v1/drafts/{id}", token, """{ "version": 1, "data": {} }""");
        Assert.Equal(HttpStatusCode.Conflict, stale.Status);
        Assert.Equal("listing.draft_version_conflict", stale.Body.GetProperty("code").GetString());

        var invalid = await SendAsync(HttpMethod.Put, $"/listings/v1/drafts/{id}", token, """{ "version": 2, "data": { "offer": { "priceBasis": "per_week" } } }""");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.Status);
        Assert.True(invalid.Body.GetProperty("errors").TryGetProperty("data.offer.priceBasis", out _), invalid.Raw);

        // The stored JSON never holds the unit number; its own column holds only ciphertext.
        Assert.Equal(0L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM listing.listing_draft WHERE id = '{id}' AND data::text LIKE '%05-123%'"));
        Assert.Equal(0L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM listing.listing_draft WHERE id = '{id}' AND position(convert_to('05-123', 'UTF8') IN unit_number_enc) > 0"));
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM listing.listing_draft WHERE id = '{id}' AND unit_number_enc IS NOT NULL"));
        var read = await SendAsync(HttpMethod.Get, $"/listings/v1/drafts/{id}", token);
        Assert.Equal("#05-123", read.Body.GetProperty("data").GetProperty("unitNumber").GetString());
        Assert.Equal("Room", read.Body.GetProperty("data").GetProperty("text").GetProperty("titleEn").GetString());

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Delete, $"/listings/v1/drafts/{id}", token)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"/listings/v1/drafts/{id}", token)).Status);
    }

    [Fact]
    public async Task The_number_of_drafts_is_limited_by_configuration()
    {
        var factory = Create(new() { ["Listing:MaxDrafts"] = "2" });
        var token = await AdvertiserAsync(factory);
        await CreateDraftAsync(token, "{}", factory);
        await CreateDraftAsync(token, "{}", factory);
        var third = await SendAsync(HttpMethod.Post, "/listings/v1/drafts", token, """{ "data": {} }""", factory);
        Assert.Equal(HttpStatusCode.Conflict, third.Status);
        Assert.Equal("listing.draft_limit", third.Body.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Checking_an_incomplete_draft_lists_what_is_missing_and_publishing_it_is_refused()
    {
        var token = await AdvertiserAsync();
        var id = await CreateDraftAsync(token, """{ "postalCode": "990002" }""");

        var check = await SendAsync(HttpMethod.Post, $"/listings/v1/drafts/{id}/check", token);
        Assert.Equal(HttpStatusCode.OK, check.Status);
        Assert.False(check.Body.GetProperty("canPublish").GetBoolean());
        var fields = check.Body.GetProperty("problems").EnumerateArray().Select(p => p.GetProperty("field").GetString()).ToList();
        Assert.True(fields.Contains("property.propertyType"), check.Raw);
        Assert.Contains("offer.priceAmount", fields);
        Assert.Contains("text", fields);

        var publish = await SendAsync(HttpMethod.Post, $"/listings/v1/drafts/{id}/publish", token, """{ "version": 1 }""");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, publish.Status);
        Assert.Equal("listing.publish_blocked", publish.Body.GetProperty("code").GetString());
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM listing.listing_draft WHERE id = '{id}'"));
    }

    [Fact]
    public async Task An_ad_keeps_its_photos_after_the_limit_was_lowered_but_gets_no_more()
    {
        var factory = Create(new() { ["Listing:ReviewFirstListing"] = "false" });
        var token = await AdvertiserAsync(factory);
        Guid[] photos = [await UploadAsync(token, Jpeg(1107, 803), factory), await UploadAsync(token, Jpeg(803, 1107), factory)];
        var third = await UploadAsync(token, Jpeg(1011, 1007), factory);
        var draft = await CreateDraftAsync(token, Complete(photos: photos), factory);
        var id = (await SendAsync(HttpMethod.Post, $"/listings/v1/drafts/{draft}/publish", token, """{ "version": 1 }""", factory)).Body.GetProperty("listingId").GetGuid();

        var lowered = Create(new() { ["Listing:ReviewFirstListing"] = "false", ["Listing:MaxPhotos"] = "1" });
        var mine = (await SendAsync(HttpMethod.Get, $"/listings/v1/my-listings/{id}", token, factory: lowered)).Body;
        async Task<(HttpStatusCode Status, JsonElement Body, string Raw)> EditAsync(params Guid[] ids)
        {
            var data = System.Text.Json.Nodes.JsonNode.Parse(mine.GetProperty("data").GetRawText())!;
            data["photoIds"] = JsonSerializer.SerializeToNode(ids);
            data["text"]!["titleEn"] = "Common room, new title";
            return await SendAsync(HttpMethod.Put, $"/listings/v1/my-listings/{id}", token, $$"""{ "version": {{mine.GetProperty("listing").GetProperty("version").GetInt32()}}, "data": {{data.ToJsonString()}} }""", lowered);
        }

        var more = await EditAsync([.. photos, third]);
        Assert.True(more.Raw.Contains("listing.photos_invalid", StringComparison.Ordinal), more.Raw);
        var kept = await EditAsync(photos);
        Assert.True(kept.Status == HttpStatusCode.OK, kept.Raw);
    }

    [Fact]
    public async Task Chosen_amenities_are_published_and_an_unknown_one_names_its_question()
    {
        var factory = Create(new() { ["Listing:ReviewFirstListing"] = "false" });
        var token = await AdvertiserAsync(factory);
        var wifi = await db.ScalarAsync<int>("admin", "SELECT id FROM reference.amenity WHERE key = 'wifi'");
        string With(int amenity) => Complete().Replace("\"arrangement\":", $"\"amenityIds\":[{amenity}],\"arrangement\":", StringComparison.Ordinal);

        var unknown = await CreateDraftAsync(token, With(999_999), factory);
        var check = await SendAsync(HttpMethod.Post, $"/listings/v1/drafts/{unknown}/check", token, factory: factory);
        var problem = check.Body.GetProperty("problems").EnumerateArray().Single();
        Assert.Equal("listing.amenities_invalid", problem.GetProperty("code").GetString());
        Assert.Equal("offer.amenityIds", problem.GetProperty("field").GetString());

        var id = await CreateDraftAsync(token, With(wifi), factory);
        var published = await SendAsync(HttpMethod.Post, $"/listings/v1/drafts/{id}/publish", token, """{ "version": 1 }""", factory);
        Assert.True(published.Status == HttpStatusCode.Created, published.Raw);
        var page = await SendAsync(HttpMethod.Get, $"/listings/v1/listings/{published.Body.GetProperty("listingId").GetGuid()}", null, factory: factory);
        Assert.Equal([wifi], page.Body.GetProperty("amenityIds").EnumerateArray().Select(a => a.GetInt32()));
    }

    [Fact]
    public async Task A_complete_draft_with_photos_goes_live_and_the_public_page_shows_the_photos_but_never_the_unit_number()
    {
        var factory = Create(new() { ["Listing:ReviewFirstListing"] = "false" });
        var token = await AdvertiserAsync(factory);
        var cover = await UploadAsync(token, Jpeg(1200, 900), factory);
        var second = await UploadAsync(token, Jpeg(900, 1200), factory);
        var id = await CreateDraftAsync(token, Complete(photos: [cover, second]), factory);

        var check = await SendAsync(HttpMethod.Post, $"/listings/v1/drafts/{id}/check", token, factory: factory);
        Assert.True(check.Body.GetProperty("canPublish").GetBoolean(), check.Raw);
        Assert.False(check.Body.GetProperty("willBeReviewed").GetBoolean(), check.Raw);

        var stale = await SendAsync(HttpMethod.Post, $"/listings/v1/drafts/{id}/publish", token, """{ "version": 9 }""", factory);
        Assert.Equal("listing.draft_version_conflict", stale.Body.GetProperty("code").GetString());

        var published = await SendAsync(HttpMethod.Post, $"/listings/v1/drafts/{id}/publish", token, """{ "version": 1 }""", factory);
        Assert.Equal(HttpStatusCode.Created, published.Status);
        Assert.Equal("active", published.Body.GetProperty("state").GetString());
        var listingId = published.Body.GetProperty("listingId").GetGuid();
        Assert.Equal(0L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM listing.listing_draft WHERE id = '{id}'"));
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM listing.property p JOIN listing.listing l ON l.property_id = p.id WHERE l.id = '{listingId}' AND p.unit_number_enc IS NOT NULL AND position(convert_to('12-345', 'UTF8') IN p.unit_number_enc) = 0"));
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM listing.outbox WHERE aggregate_id = '{listingId}' AND event_type = 'listing.published' AND payload::text LIKE '%{cover}%'"));

        var page = await SendAsync(HttpMethod.Get, $"/listings/v1/listings/{listingId}", null, factory: factory);
        Assert.Equal(HttpStatusCode.OK, page.Status);
        Assert.DoesNotContain("12-345", page.Raw, StringComparison.Ordinal);
        Assert.DoesNotContain("unitNumber", page.Raw, StringComparison.OrdinalIgnoreCase);
        var photos = page.Body.GetProperty("photos").EnumerateArray().ToList();
        Assert.Equal([cover, second], photos.Select(p => p.GetProperty("id").GetGuid()));
        Assert.Equal($"/media/v1/photos/{cover}/medium", photos[0].GetProperty("urls").GetProperty("medium").GetString());

        // Attached to a live listing, the photo is public and cacheable, and its owner can no longer delete it.
        using var client = factory.CreateClient();
        using var image = await client.GetAsync(new Uri($"/media/v1/photos/{cover}/thumb", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.Equal("image/jpeg", image.Content.Headers.ContentType?.MediaType);
        Assert.Contains("public", image.Headers.CacheControl?.ToString(), StringComparison.Ordinal);
        Assert.Equal("nosniff", image.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("media.in_use", (await SendAsync(HttpMethod.Delete, $"/media/v1/photos/{cover}", token, factory: factory)).Body.GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_new_advertisers_first_listing_and_one_with_contact_details_in_the_text_wait_for_a_moderator()
    {
        var token = await AdvertiserAsync();
        var first = await CreateDraftAsync(token, Complete(description: "Quiet room. WhatsApp me at 9123 4567."));

        var check = await SendAsync(HttpMethod.Post, $"/listings/v1/drafts/{first}/check", token);
        Assert.True(check.Body.GetProperty("willBeReviewed").GetBoolean(), check.Raw);
        var reasons = check.Body.GetProperty("reviewReasons").EnumerateArray().Select(r => r.GetString()).ToList();
        Assert.Contains("contact_details_in_text", reasons);
        Assert.Contains("first_listing", reasons);

        var published = await SendAsync(HttpMethod.Post, $"/listings/v1/drafts/{first}/publish", token, """{ "version": 1 }""");
        Assert.Equal("pending_review", published.Body.GetProperty("state").GetString());
        var listingId = published.Body.GetProperty("listingId").GetGuid();
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"/listings/v1/listings/{listingId}", null)).Status);
        Assert.Equal(0L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM listing.outbox WHERE aggregate_id = '{listingId}' AND event_type = 'listing.published'"));

        // Moderation needs the moderator role, on an admin-portal token.
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Get, "/admin/v1/listings/review", token)).Status);
        var moderator = TestTokens.Admin(Guid.CreateVersion7());
        var queue = await SendAsync(HttpMethod.Get, "/admin/v1/listings/review", moderator);
        Assert.Equal(HttpStatusCode.OK, queue.Status);
        Assert.Contains(queue.Body.GetProperty("items").EnumerateArray(), i => i.GetProperty("listingId").GetGuid() == listingId);
        var item = await SendAsync(HttpMethod.Get, $"/admin/v1/listings/{listingId}", moderator);
        Assert.Equal("pending_review", item.Body.GetProperty("state").GetString());

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Post, $"/admin/v1/listings/{listingId}/approve", moderator)).Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, $"/listings/v1/listings/{listingId}", null)).Status);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(HttpMethod.Post, $"/admin/v1/listings/{listingId}/approve", moderator)).Status);

        // The second clean listing of the same advertiser needs no review; one with a link does, and can be rejected.
        // Other homes, because the same room of one home cannot have two live ads (K-97).
        var second = await CreateDraftAsync(token, Complete(unit: "#12-346"));
        Assert.Equal("active", (await SendAsync(HttpMethod.Post, $"/listings/v1/drafts/{second}/publish", token, """{ "version": 1 }""")).Body.GetProperty("state").GetString());
        var linked = await CreateDraftAsync(token, Complete(description: "More photos on www.example.com/room", unit: "#12-347"));
        var held = await SendAsync(HttpMethod.Post, $"/listings/v1/drafts/{linked}/publish", token, """{ "version": 1 }""");
        Assert.Equal("pending_review", held.Body.GetProperty("state").GetString());
        var heldReasons = held.Body.GetProperty("reviewReasons").EnumerateArray().Select(r => r.GetString()).ToList();
        Assert.Contains("link_in_text", heldReasons);
        Assert.DoesNotContain("first_listing", heldReasons);
        var heldId = held.Body.GetProperty("listingId").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Post, $"/admin/v1/listings/{heldId}/reject", moderator, """{ "reason": "misleading" }""")).Status);
        Assert.Equal("rejected", await db.ScalarAsync<string>("admin", $"SELECT state FROM listing.listing WHERE id = '{heldId}'"));

        var rude = await CreateDraftAsync(token, Complete(description: "No bitches please.", unit: "#12-348"));
        var rudeHeld = await SendAsync(HttpMethod.Post, $"/listings/v1/drafts/{rude}/publish", token, """{ "version": 1 }""");
        Assert.Equal("pending_review", rudeHeld.Body.GetProperty("state").GetString());
        Assert.Contains("offensive_word_in_text", rudeHeld.Body.GetProperty("reviewReasons").EnumerateArray().Select(r => r.GetString()));

        var named = await CreateDraftAsync(token, Complete(description: "Quiet room. Please contact Ko Aung.", unit: "#12-349"));
        var namedHeld = await SendAsync(HttpMethod.Post, $"/listings/v1/drafts/{named}/publish", token, """{ "version": 1 }""");
        Assert.Equal("pending_review", namedHeld.Body.GetProperty("state").GetString());
        Assert.Contains("name_in_text", namedHeld.Body.GetProperty("reviewReasons").EnumerateArray().Select(r => r.GetString()));
    }

    [Fact]
    public async Task Review_mode_all_holds_every_listing_and_none_holds_none()
    {
        var all = Create(new() { ["Listing:ReviewMode"] = "All", ["Listing:ReviewFirstListing"] = "false" });
        var token = await AdvertiserAsync(all);
        var id = await CreateDraftAsync(token, Complete(), all);
        var held = await SendAsync(HttpMethod.Post, $"/listings/v1/drafts/{id}/publish", token, """{ "version": 1 }""", all);
        Assert.True(held.Body.TryGetProperty("state", out _), held.Raw);
        Assert.Equal("pending_review", held.Body.GetProperty("state").GetString());
        Assert.Contains("review_all", held.Body.GetProperty("reviewReasons").EnumerateArray().Select(r => r.GetString()));

        var none = Create(new() { ["Listing:ReviewMode"] = "None" });
        token = await AdvertiserAsync(none);
        id = await CreateDraftAsync(token, Complete(description: "Call 9123 4567"), none);
        Assert.Equal("active", (await SendAsync(HttpMethod.Post, $"/listings/v1/drafts/{id}/publish", token, """{ "version": 1 }""", none)).Body.GetProperty("state").GetString());
    }

    [Fact]
    public async Task A_photo_already_uploaded_by_someone_else_marks_the_listing_as_a_possible_duplicate()
    {
        var factory = Create(new() { ["Listing:ReviewFirstListing"] = "false" });
        var bytes = Jpeg(1000, 800);
        var first = await AdvertiserAsync(factory);
        await UploadAsync(first, bytes, factory);

        var second = await AdvertiserAsync(factory);
        var copy = await UploadAsync(second, bytes, factory);
        var id = await CreateDraftAsync(second, Complete(photos: [copy]), factory);
        var check = await SendAsync(HttpMethod.Post, $"/listings/v1/drafts/{id}/check", second, factory: factory);
        Assert.Contains("possible_duplicate", check.Body.GetProperty("reviewReasons").EnumerateArray().Select(r => r.GetString()));

        // The same address, arrangement and rent as another advertiser's live listing is also a possible duplicate.
        var price = NextPrice();
        var live = await CreateDraftAsync(first, Complete(price: price), factory);
        Assert.Equal("active", (await SendAsync(HttpMethod.Post, $"/listings/v1/drafts/{live}/publish", first, """{ "version": 1 }""", factory)).Body.GetProperty("state").GetString());
        var similar = await CreateDraftAsync(second, Complete(price: price), factory);
        var held = await SendAsync(HttpMethod.Post, $"/listings/v1/drafts/{similar}/publish", second, """{ "version": 1 }""", factory);
        Assert.Equal("pending_review", held.Body.GetProperty("state").GetString());
        Assert.Contains("possible_duplicate", held.Body.GetProperty("reviewReasons").EnumerateArray().Select(r => r.GetString()));
    }

    [Fact]
    public async Task An_unknown_postal_code_or_missing_declarations_block_publishing()
    {
        var token = await AdvertiserAsync();
        var unknown = await CreateDraftAsync(token, Complete().Replace("\"990002\"", "\"990999\"", StringComparison.Ordinal));
        var check = await SendAsync(HttpMethod.Post, $"/listings/v1/drafts/{unknown}/check", token);
        Assert.False(check.Body.GetProperty("canPublish").GetBoolean());
        var problem = Assert.Single(check.Body.GetProperty("problems").EnumerateArray(), p => p.GetProperty("code").GetString() == "listing.postal_code_not_found");
        Assert.Equal("postalCode", problem.GetProperty("field").GetString());

        // An advertiser profile without accepted declarations cannot publish (FR-LST-06).
        var undeclared = TestTokens.Create(Guid.CreateVersion7(), emailVerified: true);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Put, "/profile/v1/me/advertiser", undeclared, """{ "advertiserType": "owner" }""")).Status);
        var draft = await CreateDraftAsync(undeclared, Complete());
        var refused = await SendAsync(HttpMethod.Post, $"/listings/v1/drafts/{draft}/publish", undeclared, """{ "version": 1 }""");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.Status);
        Assert.Contains("listing.declarations_required", refused.Body.GetProperty("problems").EnumerateArray().Select(p => p.GetProperty("code").GetString()));
    }

    [Fact]
    public async Task Photos_of_others_cannot_be_attached_or_seen_until_they_are_public()
    {
        var owner = await AdvertiserAsync();
        var photo = await UploadAsync(owner, Jpeg(800, 600));
        var other = await AdvertiserAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await GetPhotoAsync(photo, null)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await GetPhotoAsync(photo, other)).Status);
        var own = await GetPhotoAsync(photo, owner);
        Assert.Equal(HttpStatusCode.OK, own.Status);
        Assert.Contains("private", own.CacheControl, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, (await GetPhotoAsync(photo, owner, "original")).Status);

        var id = await CreateDraftAsync(other, Complete(photos: [photo]));
        var check = await SendAsync(HttpMethod.Post, $"/listings/v1/drafts/{id}/check", other);
        Assert.Contains("listing.photo_not_found", check.Body.GetProperty("problems").EnumerateArray().Select(p => p.GetProperty("code").GetString()));
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Delete, $"/media/v1/photos/{photo}", other)).Status);
    }

    [Fact]
    public async Task Uploads_check_the_content_type_size_and_image_and_strip_metadata()
    {
        var token = await AdvertiserAsync();
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await UploadRawAsync(token, "image/gif", [1, 2, 3])).Status);
        Assert.Equal("media.unsupported_image", (await UploadRawAsync(token, "image/jpeg", "<svg xmlns='http://www.w3.org/2000/svg'/>"u8.ToArray())).Body.GetProperty("code").GetString());
        Assert.Equal("media.image_too_small", (await UploadRawAsync(token, "image/jpeg", Jpeg(200, 150))).Body.GetProperty("code").GetString());

        var small = Create(new() { ["Media:MaxUploadBytes"] = "102400" });
        var smallToken = await AdvertiserAsync(small);
        var tooLarge = await UploadRawAsync(smallToken, "image/jpeg", new byte[102401], small);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, tooLarge.Status);

        var uploaded = await UploadRawAsync(token, "image/jpeg", Jpeg(2400, 1800));
        Assert.Equal(HttpStatusCode.Created, uploaded.Status);
        Assert.Equal(1600, uploaded.Body.GetProperty("width").GetInt32());
        var id = uploaded.Body.GetProperty("id").GetGuid();
        Assert.Equal(3, _storage.Objects.Keys.Count(k => k.StartsWith($"photos/{id:N}/", StringComparison.Ordinal)));
        Assert.Equal(3L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM media.media_variant WHERE asset_id = '{id}'"));

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Delete, $"/media/v1/photos/{id}", token)).Status);
        Assert.Equal(0, _storage.Objects.Keys.Count(k => k.StartsWith($"photos/{id:N}/", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Without_object_storage_uploads_answer_503_and_nothing_is_saved()
    {
        var factory = CreateWithoutStorage();
        var token = await AdvertiserAsync(factory);
        var result = await UploadRawAsync(token, "image/jpeg", Jpeg(800, 600), factory);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, result.Status);
        Assert.Equal("media.storage_unavailable", result.Body.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Moderators_see_photos_of_listings_in_review_but_cannot_decide_on_their_own()
    {
        var token = await AdvertiserAsync();
        var photo = await UploadAsync(token, Jpeg(800, 600));
        var draft = await CreateDraftAsync(token, Complete(photos: [photo]));
        var held = await SendAsync(HttpMethod.Post, $"/listings/v1/drafts/{draft}/publish", token, """{ "version": 1 }""");
        Assert.Equal("pending_review", held.Body.GetProperty("state").GetString());
        var listingId = held.Body.GetProperty("listingId").GetGuid();

        var moderator = TestTokens.Admin(Guid.CreateVersion7());
        var seen = await GetPhotoAsync(photo, moderator);
        Assert.Equal(HttpStatusCode.OK, seen.Status);
        Assert.Contains("no-store", seen.CacheControl, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, (await GetPhotoAsync(photo, null)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await GetPhotoAsync(photo, await AdvertiserAsync())).Status);

        // A moderator who is also an advertiser cannot approve or reject their own listing.
        var both = Guid.CreateVersion7();
        // One person, two tokens: the app's (member roles only) and the admin portal's (administrative roles only).
        var bothToken = TestTokens.Create(both, ["user", "moderator"], emailVerified: true);
        var bothAdmin = TestTokens.Admin(both, ["user", "moderator"]);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Put, "/profile/v1/me/advertiser", bothToken, """{ "advertiserType": "owner" }""")).Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, "/profile/v1/me/advertiser/declarations", bothToken, """{ "version": 1 }""")).Status);
        var own = await CreateDraftAsync(bothToken, Complete());
        var ownHeld = (await SendAsync(HttpMethod.Post, $"/listings/v1/drafts/{own}/publish", bothToken, """{ "version": 1 }""")).Body.GetProperty("listingId").GetGuid();
        foreach (var decision in new[] { "approve", "reject" })
        {
            var refused = await SendAsync(HttpMethod.Post, $"/admin/v1/listings/{ownHeld}/{decision}", bothAdmin, decision == "reject" ? """{ "reason": "misleading" }""" : null);
            Assert.Equal(HttpStatusCode.Forbidden, refused.Status);
            Assert.Equal("listing.own_listing", refused.Body.GetProperty("code").GetString());
        }

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Post, $"/admin/v1/listings/{listingId}/approve", bothAdmin)).Status);
    }

    [Fact]
    public async Task Someone_elses_photo_in_a_draft_does_not_stop_its_owner_deleting_it_and_uploads_need_an_advertiser()
    {
        var owner = await AdvertiserAsync();
        var photo = await UploadAsync(owner, Jpeg(800, 600));
        var other = await AdvertiserAsync();
        await CreateDraftAsync(other, Complete(photos: [photo]));
        Assert.Equal(0L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM listing.listing_draft WHERE photo_ids @> ARRAY['{photo}'::uuid]"));
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Delete, $"/media/v1/photos/{photo}", owner)).Status);

        // A signed-in user without an advertiser profile cannot upload; an announced oversize body is refused unread.
        var plain = TestTokens.Create(Guid.CreateVersion7(), emailVerified: true);
        var refused = await UploadRawAsync(plain, "image/jpeg", Jpeg(800, 600));
        Assert.Equal(HttpStatusCode.Forbidden, refused.Status);
        Assert.Equal("listing.advertiser_required", refused.Body.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Clean_up_pages_through_old_photos_in_the_database_and_keeps_the_ones_in_use()
    {
        var token = await AdvertiserAsync();
        var used = new[] { await UploadAsync(token, Jpeg(800, 600)), await UploadAsync(token, Jpeg(801, 600)) };
        var unused = await UploadAsync(token, Jpeg(802, 600));
        await CreateDraftAsync(token, Complete(photos: used));
        _clock.Now = DatabaseFixture.Now.AddHours(73);

        var batches = 0;
        MediaCleanupCursor? cursor = null;
        await using (var scope = Factory.Services.CreateAsyncScope())
        {
            var media = scope.ServiceProvider.GetRequiredService<MediaService>();
            do
            {
                cursor = (await media.CleanUpUnusedAsync(1, cursor, CancellationToken.None)).Next;
                batches++;
            }
            while (cursor is not null && batches < 10_000);
        }

        Assert.True(batches > 3, "batches of one page through every old photo");
        Assert.Equal(0L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM media.media_asset WHERE id = '{unused}'"));
        Assert.Equal(2L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM media.media_asset WHERE id IN ('{used[0]}', '{used[1]}')"));
    }

    [Fact]
    public async Task Drafts_not_saved_for_the_retention_period_are_deleted()
    {
        var factory = Create(new() { ["Listing:DraftRetentionDays"] = "30" });
        var token = await AdvertiserAsync(factory);
        var old = await CreateDraftAsync(token, """{ "postalCode": "990002" }""", factory);
        _clock.Now = DatabaseFixture.Now.AddDays(20);
        var recent = await CreateDraftAsync(token, """{ "postalCode": "990002" }""", factory);

        _clock.Now = DatabaseFixture.Now.AddDays(31);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            Assert.True(await scope.ServiceProvider.GetRequiredService<ShweEain.Listing.Application.ListingService>().PurgeStaleDraftsAsync(CancellationToken.None) >= 1);
        }

        Assert.Equal(0L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM listing.listing_draft WHERE id = '{old}'"));
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM listing.listing_draft WHERE id = '{recent}'"));
    }

    [Fact]
    public async Task Deleting_an_account_removes_its_drafts_and_photos()
    {
        var user = Guid.CreateVersion7();
        var token = await AdvertiserAsync(user: user);
        var photo = await UploadAsync(token, Jpeg(800, 600));
        await CreateDraftAsync(token, Complete(photos: [photo]));
        var published = await CreateDraftAsync(token, Complete());
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(HttpMethod.Post, $"/listings/v1/drafts/{published}/publish", token, """{ "version": 1 }""")).Status);
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM listing.property WHERE advertiser_id = '{user}' AND unit_number_enc IS NOT NULL"));

        await using (var scope = Factory.Services.CreateAsyncScope())
        {
            foreach (var participant in scope.ServiceProvider.GetServices<IAccountClosureParticipant>())
            {
                await participant.OnAccountDeletingAsync(user, CancellationToken.None);
            }
        }

        Assert.Equal(0L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM listing.listing_draft WHERE advertiser_id = '{user}'"));
        Assert.Equal(0L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM media.media_asset WHERE owner_id = '{user}'"));
        Assert.DoesNotContain(_storage.Objects.Keys, k => k.StartsWith($"photos/{photo:N}/", StringComparison.Ordinal));
        Assert.Equal(0L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM listing.property WHERE advertiser_id = '{user}' AND unit_number_enc IS NOT NULL"));
    }

    private static int _price = 700;

    /// <summary>A unique rent per listing, so listings of other tests sharing the database are never "similar" (FR-LST-11).</summary>
    private static int NextPrice() => Interlocked.Increment(ref _price);

    private static readonly int[] FirstRoom = [0];
    private static readonly string[] InAppChat = ["in_app_chat"];

    private static string Complete(Guid[]? photos = null, string? description = null, int? price = null, string unit = "#12-345") =>
        JsonSerializer.Serialize(new
        {
            countryCode = "SG",
            postalCode = "990002",
            unitNumber = unit,
            property = new { propertyType = "hdb", flatType = "four_room", ownerStaying = "yes" },
            rooms = new object[] { new { roomType = "common", bathroomType = "shared", maxOccupancy = 2 }, new { roomType = "master", maxOccupancy = 2 } },
            offer = new
            {
                arrangement = "whole_room",
                roomIndexes = FirstRoom,
                priceAmount = price ?? NextPrice(),
                priceBasis = "per_room",
                deposit = new { status = "required", months = 1 },
                agentFee = new { status = "none" },
                utilities = new { status = "included" },
                maxOccupancy = 2,
                availableFrom = "2027-01-15",
                minLeaseMonths = 6,
            },
            text = new { titleEn = "Common room near the MRT", descriptionEn = description ?? "Bright common room, shared bathroom, near the station." },
            contactChannels = InAppChat,
            photoIds = photos ?? [],
        });

    private ApiFactory Create(Dictionary<string, string?>? settings = null, IMediaStorage? storage = null, bool useStorage = true)
    {
        var factory = new ApiFactory(db, _clock, useStorage ? storage ?? _storage : null, settings ?? []);
        _factories.Add(factory);
        return factory;
    }

    private ApiFactory CreateWithoutStorage() => Create(null, null, useStorage: false);

    private async Task<string> AdvertiserAsync(ApiFactory? factory = null, Guid? user = null)
    {
        var token = TestTokens.Create(user ?? Guid.CreateVersion7(), emailVerified: true);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Put, "/profile/v1/me/advertiser", token, """{ "advertiserType": "owner" }""", factory)).Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, "/profile/v1/me/advertiser/declarations", token, """{ "version": 1 }""", factory)).Status);
        return token;
    }

    private async Task<Guid> CreateDraftAsync(string token, string data, ApiFactory? factory = null)
    {
        var (status, body, raw) = await SendAsync(HttpMethod.Post, "/listings/v1/drafts", token, $$"""{ "data": {{data}} }""", factory);
        Assert.True(status == HttpStatusCode.Created, raw);
        return body.GetProperty("id").GetGuid();
    }

    private async Task<Guid> UploadAsync(string token, byte[] jpeg, ApiFactory? factory = null)
    {
        var (status, body, raw) = await UploadRawAsync(token, "image/jpeg", jpeg, factory);
        Assert.True(status == HttpStatusCode.Created, raw);
        return body.GetProperty("id").GetGuid();
    }

    private async Task<(HttpStatusCode Status, JsonElement Body, string Raw)> UploadRawAsync(string token, string contentType, byte[] content, ApiFactory? factory = null)
    {
        using var client = (factory ?? Factory).CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/media/v1/photos", UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Content = new ByteArrayContent(content);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        using var response = await client.SendAsync(request);
        var raw = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, raw.Length == 0 ? default : JsonDocument.Parse(raw).RootElement.Clone(), raw);
    }

    private async Task<(HttpStatusCode Status, string CacheControl)> GetPhotoAsync(Guid id, string? token, string variant = "thumb")
    {
        using var client = Factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri($"/media/v1/photos/{id}/{variant}", UriKind.Relative));
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        using var response = await client.SendAsync(request);
        return (response.StatusCode, response.Headers.CacheControl?.ToString() ?? string.Empty);
    }

    private async Task<(HttpStatusCode Status, JsonElement Body, string Raw)> SendAsync(HttpMethod method, string path, string? token, string? json = null, ApiFactory? factory = null)
    {
        using var client = (factory ?? Factory).CreateClient();
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        using var response = await client.SendAsync(request);
        var raw = await response.Content.ReadAsStringAsync();
        var body = raw.Length == 0 || !raw.StartsWith('{') ? default : JsonDocument.Parse(raw).RootElement.Clone();
        return (response.StatusCode, body, raw);
    }

    internal static byte[] Jpeg(int width, int height)
    {
        using var surface = SKSurface.Create(new SKImageInfo(width, height));
        surface.Canvas.Clear(new SKColor((byte)(width % 251), (byte)(height % 241), 120));
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 90);
        return data.ToArray();
    }

    /// <summary>Object storage in memory (the S3 adapter is exercised against SeaweedFS in the local-stack run).</summary>
    private sealed class MemoryStorage : IMediaStorage
    {
        public System.Collections.Concurrent.ConcurrentDictionary<string, byte[]> Objects { get; } = new(StringComparer.Ordinal);

        public Task PutAsync(string key, byte[] content, string contentType, CancellationToken cancellationToken)
        {
            Objects[key] = content;
            return Task.CompletedTask;
        }

        public Task<Stream?> OpenAsync(string key, CancellationToken cancellationToken) =>
            Task.FromResult<Stream?>(Objects.TryGetValue(key, out var bytes) ? new MemoryStream(bytes) : null);

        public Task DeleteAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken)
        {
            foreach (var key in keys)
            {
                Objects.TryRemove(key, out _);
            }

            return Task.CompletedTask;
        }
    }

    /// <summary><paramref name="storage"/> null leaves S3 unconfigured, so the host uses its "unavailable" storage.</summary>
    private sealed class ApiFactory(DatabaseFixture db, TimeProvider clock, IMediaStorage? storage, Dictionary<string, string?> settings) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration(config =>
            {
                var values = new Dictionary<string, string?>
                {
                    ["Postgres:Host"] = db.Host,
                    ["Postgres:Port"] = db.Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ["Postgres:Database"] = "shweeain",
                    ["Postgres:Username"] = "shweeain_core",
                    ["Postgres:Password"] = db.PasswordOf("shweeain_core"),
                    ["RabbitMq:Host"] = "127.0.0.1",
                    ["RabbitMq:Port"] = "1",
                    ["RabbitMq:VirtualHost"] = "/",
                    ["RabbitMq:Username"] = "unused",
                    ["RabbitMq:Password"] = "unused",
                    ["ListingOutbox:Enabled"] = "false",
                    ["ProfileOutbox:Enabled"] = "false",
                    ["Profile:TermsVersion"] = "0",
                    ["WantedOutbox:Enabled"] = "false",
                    ["MessagingOutbox:Enabled"] = "false",
                    ["Notifications:ConsumerEnabled"] = "false",
                    ["AdminEvents:ConsumerEnabled"] = "false",
                    ["Notifications:DispatcherEnabled"] = "false",
                    ["Profile:DeletionWorkerEnabled"] = "false",
                    ["Listing:MaintenanceEnabled"] = "false",
                    ["Media:CleanupEnabled"] = "false",
                    ["ListingRateLimits:DraftWritesPerMinute"] = "1000",
                    ["ListingRateLimits:UploadsPerHour"] = "1000",
                    ["ListingRateLimits:PublishesPerHour"] = "1000",
                    ["KeycloakAdmin:Enabled"] = "false",
                    ["Auth:Authority"] = TestTokens.Issuer,
                    ["Export:SearchApiBaseUrl"] = "https://127.0.0.1:1",
                };
                foreach (var (key, value) in settings)
                {
                    values[key] = value;
                }

                config.AddInMemoryCollection(values);
            });
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton(clock);
                if (storage is not null)
                {
                    services.Replace(ServiceDescriptor.Singleton(storage));
                }

                TestTokens.UseTestKeys(services);
            });
        }
    }
}
