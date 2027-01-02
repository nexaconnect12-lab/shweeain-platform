using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.IO.Compression;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using ShweEain.Admin.Application;
using ShweEain.BuildingBlocks.Hosting.Security;
using ShweEain.BuildingBlocks.Infrastructure.Persistence;
using ShweEain.Core.Api.Profile;
using ShweEain.Core.Api.Retention;
using ShweEain.Media.Application;
using ShweEain.Media.Domain;
using ShweEain.Profile.Application;
using ShweEain.Profile.Infrastructure;

namespace ShweEain.Core.Api.Export;

/// <summary>Where the export reads saved rooms and searches, which Search.Api owns (section <c>Export</c>, ADR-0020).</summary>
internal sealed class ExportOptions
{
    public const string SectionName = "Export";

    [Required, Url] public string SearchApiBaseUrl { get; set; } = string.Empty;

    [Range(1, 60)] public int SearchApiTimeoutSeconds { get; set; } = 10;

    /// <summary>The call carries the person's token. Only turn off in Development or on a private network.</summary>
    public bool RequireHttps { get; set; } = true;

    /// <summary>
    /// Base64, the same as Search.Api's <c>Search:CursorSigningKey</c>: for downloads by link, where there is no token of
    /// the person (K-204). Empty: those downloads come without saved rooms and searches, and say so.
    /// </summary>
    public string? SavedItemsKey { get; set; }

    /// <summary>Exports running at the same time in this process, besides one per person.</summary>
    [Range(1, 50)] public int MaxConcurrent { get; set; } = 2;

    /// <summary>The longest one export may take, download included.</summary>
    [Range(1, 240)] public int MaxMinutes { get; set; } = 30;
}

/// <summary>One export per person and a few per process: each reads every module and all photos.</summary>
internal sealed class ExportGate(IOptions<ExportOptions> options)
{
    private readonly Lock _lock = new();
    private readonly HashSet<Guid> _running = [];

    /// <summary>Null when the person already has one running or the process is busy.</summary>
    public IDisposable? TryEnter(Guid userId)
    {
        lock (_lock)
        {
            return _running.Count < options.Value.MaxConcurrent && _running.Add(userId) ? new Place(this, userId) : null;
        }
    }

    private sealed class Place(ExportGate gate, Guid userId) : IDisposable
    {
        public void Dispose()
        {
            lock (gate._lock)
            {
                gate._running.Remove(userId);
            }
        }
    }
}

internal interface ISavedItemsReader
{
    /// <summary>Saved rooms and searches of the caller. The caller's own token is passed on, so Search.Api decides what they may see.</summary>
    Task<IReadOnlyList<PersonalDataSection>> ReadAsync(string bearerToken, CancellationToken cancellationToken);

    /// <summary>The same for somebody who cannot sign in, whose link was checked before; null when no key is configured.</summary>
    Task<IReadOnlyList<PersonalDataSection>?> ReadByLinkAsync(Guid userId, CancellationToken cancellationToken);
}

internal sealed class SearchApiSavedItemsReader(HttpClient http, IOptions<ExportOptions> options, TimeProvider clock) : ISavedItemsReader
{
    /// <summary>More pages than the most saved rooms allowed can need; stops a cursor that never ends.</summary>
    private const int MaxPages = 200;

    public async Task<IReadOnlyList<PersonalDataSection>> ReadAsync(string bearerToken, CancellationToken cancellationToken)
    {
        var rooms = new JsonArray();
        string? cursor = null;
        var pages = 0;
        do
        {
            var page = await GetAsync("search/v1/saved-listings" + (cursor is null ? string.Empty : "?cursor=" + Uri.EscapeDataString(cursor)), bearerToken, cancellationToken).ConfigureAwait(false);
            foreach (var item in page["items"]!.AsArray())
            {
                // The card itself is someone else's ad; the person's own data is that and when they saved it.
                rooms.Add(new JsonObject { ["listingId"] = item!["listingId"]!.DeepClone(), ["savedAt"] = item["savedAt"]!.DeepClone(), ["available"] = item["available"]!.DeepClone() });
            }

            cursor = page["nextCursor"]?.GetValue<string>();
        }
        while (cursor is not null && ++pages < MaxPages);

        if (cursor is not null)
        {
            throw new HttpRequestException("Search.Api returned more saved rooms than expected."); // an error, never a shortened list
        }

        var searches = await GetAsync("search/v1/saved-searches", bearerToken, cancellationToken).ConfigureAwait(false);
        return [new PersonalDataSection("savedRooms", rooms.ToJsonString()), new PersonalDataSection("savedSearches", searches["items"]!.ToJsonString())];
    }

    public async Task<IReadOnlyList<PersonalDataSection>?> ReadByLinkAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (SavedItemsTicket.Key(options.Value.SavedItemsKey) is not { } key)
        {
            return null;
        }

        using var response = await http.PostAsJsonAsync(new Uri(SavedItemsTicket.Path[1..], UriKind.Relative), SavedItemsTicket.Create(key, userId, clock.GetUtcNow()), cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var items = JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false)) ?? throw new JsonException("Empty answer.");
        return [new PersonalDataSection("savedRooms", items["savedRooms"]!.ToJsonString()), new PersonalDataSection("savedSearches", items["savedSearches"]!.ToJsonString())];
    }

    private async Task<JsonNode> GetAsync(string path, string bearerToken, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false)) ?? throw new JsonException("Empty answer.");
    }
}

/// <summary>
/// The data export (FR-ACC-05, C-06, ADR-0020): one ZIP with <c>data.json</c>, a short explanation and the person's
/// photos. Everything but the messages and photos is read before the answer starts, so a failure is an error answer.
/// Messages and photos are streamed; when one cannot be read the download breaks off, without the end of the ZIP.
/// </summary>
internal sealed class DataExport(IEnumerable<IPersonalDataSource> sources, IEnumerable<IPersonalDataPages> streams, ISavedItemsReader saved, MediaService media, IOptions<RetentionOptions> retention, TimeProvider clock)
{
    private static readonly JsonWriterOptions Indented = new() { Indented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public async Task<PreparedExport> PrepareAsync(Guid userId, string? email, string? bearerToken, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var request = new PersonalDataRequest(userId, now.AddDays(-retention.Value.EndedAdDays));
        var sections = new List<PersonalDataSection>();
        foreach (var source in sources)
        {
            sections.AddRange(await source.ReadAsync(request, cancellationToken).ConfigureAwait(false));
        }

        // Somebody with a link cannot sign in and has no token (K-204).
        var savedItems = bearerToken is null
            ? await saved.ReadByLinkAsync(userId, cancellationToken).ConfigureAwait(false)
            : await saved.ReadAsync(bearerToken, cancellationToken).ConfigureAwait(false);
        sections.AddRange(savedItems ?? []);
        var shown = sections.Where(s => s.Name is "listings" or "listingDrafts").SelectMany(s => PhotoIds(s.Json)).ToHashSet();
        var photos = await media.ListForExportAsync(userId, shown, cancellationToken).ConfigureAwait(false);
        sections.Add(new PersonalDataSection("photos", JsonSerializer.Serialize(photos, JsonSerializerOptions.Web)));
        if (photos.Count > 0 && await media.OpenPhotoAsync(photos[0].Id, PhotoVariant.Large, userId, viewerModerates: false, cancellationToken).ConfigureAwait(false) is { } first)
        {
            await first.DisposeAsync().ConfigureAwait(false); // photo storage answers: a failure here is still a proper error answer
        }

        using var buffer = new MemoryStream();
        await using (var json = new Utf8JsonWriter(buffer, Indented))
        {
            json.WriteStartObject();
            json.WriteNumber("formatVersion", 1);
            json.WriteString("createdAt", now);
            json.WriteStartObject("account");
            json.WriteString("id", userId);
            json.WriteString("email", email);
            json.WriteEndObject();
            foreach (var section in sections)
            {
                json.WritePropertyName(section.Name);
                using var value = JsonDocument.Parse(section.Json);
                value.RootElement.WriteTo(json);
            }

            json.WriteEndObject();
        }

        return new PreparedExport(userId, now, buffer.ToArray(), [.. photos.Select(p => p.Id)], WithoutSaved: savedItems is null);
    }

    private static List<Guid> PhotoIds(string ads)
    {
        using var json = JsonDocument.Parse(ads);
        return [.. json.RootElement.EnumerateArray().SelectMany(ad => ad.GetProperty("photoIds").EnumerateArray().Select(id => id.GetGuid()))];
    }

    public async Task WriteAsync(PreparedExport export, Stream response, CancellationToken cancellationToken)
    {
        using var output = new AsyncOutput(response);
        var zip = await ZipArchive.CreateAsync(output, ZipArchiveMode.Create, leaveOpen: true, Encoding.UTF8, cancellationToken).ConfigureAwait(false);
        await using (zip.ConfigureAwait(false))
        {
            try
            {
                await WriteEntriesAsync(zip, export, cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                output.Abandon();
                throw;
            }
        }

        await output.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task WriteEntriesAsync(ZipArchive zip, PreparedExport export, CancellationToken cancellationToken)
    {
        await AddAsync(zip, "README.txt", Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(export.WithoutSaved ? Readme + WithoutSavedNote : Readme)).ToArray(), cancellationToken).ConfigureAwait(false);
        await AddAsync(zip, "data.json", export.Json, cancellationToken).ConfigureAwait(false);
        foreach (var stream in streams)
        {
            await AddPagesAsync(zip, stream, export.UserId, cancellationToken).ConfigureAwait(false);
        }

        var missing = new List<Guid>();
        foreach (var id in export.PhotoIds)
        {
            var photo = await media.OpenPhotoAsync(id, PhotoVariant.Large, export.UserId, viewerModerates: false, cancellationToken).ConfigureAwait(false);
            if (photo is null)
            {
                missing.Add(id); // deleted since the list was read, or its file is gone
                continue;
            }

            await using (photo.ConfigureAwait(false))
            {
                // JPEG does not compress further.
                var entry = zip.CreateEntry($"photos/{id}.jpg", CompressionLevel.NoCompression);
                var target = await entry.OpenAsync(cancellationToken).ConfigureAwait(false);
                await using (target.ConfigureAwait(false))
                {
                    await photo.Content.CopyToAsync(target, cancellationToken).ConfigureAwait(false);
                }
            }
        }

        if (missing.Count > 0)
        {
            await AddAsync(zip, "photos/not-available.txt", Encoding.UTF8.GetBytes(string.Join('\n', missing) + "\n"), cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task AddPagesAsync(ZipArchive zip, IPersonalDataPages source, Guid userId, CancellationToken cancellationToken)
    {
        var target = await zip.CreateEntry(source.FileName).OpenAsync(cancellationToken).ConfigureAwait(false);
        await using (target.ConfigureAwait(false))
        {
            await target.WriteAsync("["u8.ToArray(), cancellationToken).ConfigureAwait(false);
            var first = true;
            await foreach (var page in source.ReadAsync(userId, cancellationToken).ConfigureAwait(false))
            {
                // Each page is a JSON array: join their contents into one.
                await target.WriteAsync(Encoding.UTF8.GetBytes((first ? "\n" : ",\n") + page[1..^1]), cancellationToken).ConfigureAwait(false);
                first = false;
            }

            await target.WriteAsync("\n]\n"u8.ToArray(), cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task AddAsync(ZipArchive zip, string name, byte[] content, CancellationToken cancellationToken)
    {
        var target = await zip.CreateEntry(name).OpenAsync(cancellationToken).ConfigureAwait(false);
        await using (target.ConfigureAwait(false))
        {
            await target.WriteAsync(content, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Draft Myanmar wording, to be reviewed with the app's strings (D-20).</summary>
    private const string Readme = """
        TohEain - your data

        data.json holds your account, profile, contacts, ads, drafts, room requests, saved rooms and searches,
        settings, notifications, conversations, the reports you sent and when you used AI help.
        messages.json holds the chat messages you wrote.
        photos/ holds the photos of your ads and drafts in the largest size we keep. The original files are not kept.

        Not included: messages other people wrote to you, ads you deleted, statistics, and records we keep
        for safety and legal reasons.
        This file contains private information. Keep it safe and do not share it.

        ----

        တို့အိမ် - သင့်အချက်အလက်များ

        data.json တွင် တို့အိမ်က သင့်အကြောင်း သိမ်းထားသည့် အကောင့်၊ ပရိုဖိုင်၊ ဆက်သွယ်ရန်၊ ကြော်ငြာများ၊ မူကြမ်းများ၊
        အခန်းရှာကြော်ငြာများ၊ သိမ်းထားသော အခန်းနှင့် ရှာဖွေမှုများ၊ ဆက်တင်များ၊ အသိပေးချက်များနှင့် စကားပြောများနှင့် သင်ပို့ခဲ့သော တိုင်ကြားချက်များ၊ AI အကူအညီ သုံးခဲ့သည့် အချိန်များ ပါဝင်သည်။
        messages.json တွင် သင်ရေးခဲ့သော မက်ဆေ့ချ်များ ပါဝင်သည်။
        photos/ တွင် သင့်ကြော်ငြာနှင့် မူကြမ်းများ၏ ဓာတ်ပုံများ ပါဝင်သည်။

        အခြားသူများ သင့်ထံ ရေးသော မက်ဆေ့ချ်များ၊ သင်ဖျက်ထားသော ကြော်ငြာများ၊ စာရင်းအင်းများနှင့် လုံခြုံရေး သို့မဟုတ် ဥပဒေအရ သိမ်းထားသော မှတ်တမ်းများ မပါဝင်ပါ။
        ဤဖိုင်တွင် ကိုယ်ရေးအချက်အလက်များ ပါဝင်သဖြင့် လုံခြုံစွာ သိမ်းဆည်းပါ။ မမျှဝေပါနှင့်။
        """;

    /// <summary>For a download without signing in on a server without <see cref="ExportOptions.SavedItemsKey"/>. Draft Myanmar wording (D-20).</summary>
    private const string WithoutSavedNote = """


        ----

        This file was made without signing in: your saved rooms and searches are not in it. Write to us if you want them.

        ဤဖိုင်ကို အကောင့်မဝင်ဘဲ ပြုလုပ်ထားသဖြင့် သိမ်းထားသော အခန်းများနှင့် ရှာဖွေမှုများ မပါဝင်ပါ။ ၎င်းတို့ကို လိုချင်ပါက ကျွန်ုပ်တို့ထံ စာရေးပါ။
        """;
}

internal sealed record PreparedExport(Guid UserId, DateTimeOffset CreatedAt, byte[] Json, IReadOnlyList<Guid> PhotoIds, bool WithoutSaved = false);

internal static partial class DataExportEndpoints
{
    public static WebApplicationBuilder AddDataExport(this WebApplicationBuilder builder)
    {
        builder.Services.AddOptions<ExportOptions>().Bind(builder.Configuration.GetSection(ExportOptions.SectionName)).ValidateDataAnnotations()
            .Validate(o => !o.RequireHttps || o.SearchApiBaseUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase), "Export:SearchApiBaseUrl must be https unless Export:RequireHttps is false (the call carries the person's token).")
            .Validate(o => string.IsNullOrEmpty(o.SavedItemsKey) || SavedItemsTicket.Key(o.SavedItemsKey) is not null, "Export:SavedItemsKey must be base64 of at least 32 bytes.")
            .ValidateOnStart();
        builder.Services.AddSingleton<ExportGate>();
        builder.Services.AddOptions<RecentSignInOptions>().Bind(builder.Configuration.GetSection(RecentSignInOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
        builder.Services.AddHttpClient<ISavedItemsReader, SearchApiSavedItemsReader>((services, http) =>
        {
            var options = services.GetRequiredService<IOptions<ExportOptions>>().Value;
            http.BaseAddress = new Uri(options.SearchApiBaseUrl.TrimEnd('/') + "/");
            http.Timeout = TimeSpan.FromSeconds(options.SearchApiTimeoutSeconds);
        }).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, PooledConnectionLifetime = TimeSpan.FromMinutes(5) });
        builder.Services.AddScoped<DataExport>();
        return builder;
    }

    public static IEndpointRouteBuilder MapDataExportEndpoints(this IEndpointRouteBuilder app)
    {
        // POST, not GET: it is audited, limited and must never be cached, prefetched or linked to.
        app.MapPost("/profile/v1/me/export", ExportAsync).WithName("ExportMyData").WithTags("Profile")
            .RequirePermission(Permissions.ProfileManage).RequireRateLimiting(ProfileEndpoints.ExportPolicy).RequireRecentSignIn();
        return app;
    }

    private static Task<IResult> ExportAsync(
        HttpContext http, ICurrentUser user, ProfileService profiles, DataExport export, ExportGate gate, IOptions<ExportOptions> options, AdminService admin, ILoggerFactory loggers, CancellationToken cancellationToken) =>
        ProfileEndpoints.HandleAsync(async () =>
        {
            var userId = ProfileEndpoints.UserId(user);
            await profiles.GetAsync(userId, cancellationToken).ConfigureAwait(false); // 410 for a deleted account
            var token = AuthenticationHeaderValue.Parse(http.Request.Headers.Authorization.ToString()).Parameter ?? string.Empty;
            return await SendAsync(
                http, userId, gate, options.Value, loggers,
                ct => export.PrepareAsync(userId, http.User.FindFirst("email")?.Value, token, ct),
                export,
                ct => ProfileEndpoints.AuditOwnAsync(admin, user, http, AuditActions.DataExported, ct),
                cancellationToken).ConfigureAwait(false);
        });

    /// <summary>Prepares the file, records it (<paramref name="record"/>) and streams it; one at a time per person.</summary>
    internal static async Task<IResult> SendAsync(
        HttpContext http, Guid userId, ExportGate gate, ExportOptions options, ILoggerFactory loggers,
        Func<CancellationToken, Task<PreparedExport>> prepare, DataExport export, Func<CancellationToken, Task> record, CancellationToken cancellationToken)
    {
        if (gate.TryEnter(userId) is not { } place)
        {
            return ProfileEndpoints.Problem(StatusCodes.Status429TooManyRequests, "profile.export_busy", "Another export is running; try again in a few minutes.");
        }

        http.Response.RegisterForDispose(place); // held until the download ends
        var limit = CancellationTokenSource.CreateLinkedTokenSource(http.RequestAborted);
        http.Response.RegisterForDispose(limit);
        limit.CancelAfter(TimeSpan.FromMinutes(options.MaxMinutes));
        PreparedExport prepared;
        try
        {
            prepared = await prepare(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or MediaStorageUnavailableException or IdentityProviderException || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            LogUnavailable(loggers.CreateLogger(typeof(DataExport).FullName!), ex);
            return ProfileEndpoints.Problem(StatusCodes.Status503ServiceUnavailable, "profile.export_unavailable", "Your data cannot be put together right now; try again later.");
        }

        await record(cancellationToken).ConfigureAwait(false);
        http.Response.Headers.CacheControl = "no-store";
        var name = "toheain-data-" + prepared.CreatedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".zip";
        return TypedResults.Stream(output => export.WriteAsync(prepared, output, limit.Token), "application/zip", name);
    }

    [LoggerMessage(EventId = 2104, Level = LogLevel.Error, Message = "A data export could not be prepared.")]
    private static partial void LogUnavailable(ILogger logger, Exception ex);
}
