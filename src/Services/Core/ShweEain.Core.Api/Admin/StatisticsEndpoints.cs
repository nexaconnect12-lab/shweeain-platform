using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using ShweEain.Admin.Application;
using ShweEain.BuildingBlocks.Hosting.Security;
using ShweEain.Core.Api.Export;
using ShweEain.Listing.Application;
using ShweEain.Wanted.Application;

namespace ShweEain.Core.Api.Admin;

/// <summary>Configuration section <c>Statistics</c>.</summary>
internal sealed class StatisticsOptions
{
    public const string SectionName = "Statistics";

    /// <summary>Calendar months offered, the current one included; not more than Search.Api keeps (<c>SearchStatistics:RetentionMonths</c>).</summary>
    [Range(1, 13)] public int Months { get; set; } = 13;
}

internal sealed record DaySearchesDto(DateOnly Day, long? Searches);

internal sealed record PlaceSearchesDto(string Kind, string Place, string NameEn, string? NameMy, long Searches);

/// <summary>Search.Api's answer; a null number is one below <paramref name="HideBelow"/>.</summary>
internal sealed record SearchStatisticsDto(int HideBelow, long? Total, long? NoResult, IReadOnlyList<DaySearchesDto> Days, IReadOnlyList<PlaceSearchesDto> Places, DateOnly? CountedFrom);

/// <summary>The search counts live in Search.Api's own tables, so Core.Api asks for them with the administrator's token (like the data export).</summary>
internal interface ISearchStatisticsReader
{
    /// <summary>Null when Search.Api cannot answer: the other numbers are still worth showing.</summary>
    Task<SearchStatisticsDto?> ReadAsync(DateOnly from, DateOnly to, string bearerToken, CancellationToken cancellationToken);
}

internal sealed partial class SearchApiStatisticsReader(HttpClient http, ILogger<SearchApiStatisticsReader> logger) : ISearchStatisticsReader
{
    public async Task<SearchStatisticsDto?> ReadAsync(DateOnly from, DateOnly to, string bearerToken, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri($"admin/v1/statistics/searches?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}", UriKind.Relative));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
            using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<SearchStatisticsDto>(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or NotSupportedException || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            LogUnavailable(ex);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Search.Api did not give the search counts.")]
    private partial void LogUnavailable(Exception ex);
}

/// <summary>
/// The statistics page (ADR-0024, API_DESIGN §16), for <c>admin</c> and <c>super_admin</c>: anonymous search counts from
/// Search.Api, and ads and reports per day from the records that exist now. Only complete days in the market's time zone.
/// </summary>
internal static class StatisticsEndpoints
{
    public static WebApplicationBuilder AddStatistics(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddOptions<StatisticsOptions>().Bind(builder.Configuration.GetSection(StatisticsOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
        builder.Services.AddHttpClient<ISearchStatisticsReader, SearchApiStatisticsReader>((services, http) =>
        {
            var options = services.GetRequiredService<IOptions<ExportOptions>>().Value;
            http.BaseAddress = new Uri(options.SearchApiBaseUrl.TrimEnd('/') + "/");
            http.Timeout = TimeSpan.FromSeconds(options.SearchApiTimeoutSeconds);
        }).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, PooledConnectionLifetime = TimeSpan.FromMinutes(5) });
        return builder;
    }

    public static IEndpointRouteBuilder MapStatisticsEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapAdminGroup("/statistics", "Statistics").RequirePermission(Permissions.StatisticsView).MapGet("/", ReadAsync).WithName("GetStatistics");
        return app;
    }

    private static async Task<IResult> ReadAsync(
        string? period, HttpContext http, ISearchStatisticsReader searches, ListingModerationService listings, WantedService wanted, AdminService admin,
        ListingOptions listing, IOptions<StatisticsOptions> options, TimeProvider clock, CancellationToken ct)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(listing.StatsTimeZone);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
        var months = StatisticsPeriod.Months(today, options.Value.Months);
        if (StatisticsPeriod.Parse(period ?? StatisticsPeriod.Default, today, months) is not { } range)
        {
            return AdminEndpoints.Invalid("period", "period is 7d, 30d or one of the months offered (yyyy-MM).");
        }

        var (from, to) = range;
        var start = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(from.ToDateTime(TimeOnly.MinValue), zone));
        var end = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(to.AddDays(1).ToDateTime(TimeOnly.MinValue), zone));
        var token = AuthenticationHeaderValue.Parse(http.Request.Headers.Authorization.ToString()).Parameter ?? string.Empty;
        var found = await searches.ReadAsync(from, to, token, ct).ConfigureAwait(false);
        var (published, rented) = await listings.CountPerDayAsync(start, end, listing.StatsTimeZone, ct).ConfigureAwait(false);
        var requests = await wanted.CountPublishedPerDayAsync(start, end, listing.StatsTimeZone, ct).ConfigureAwait(false);
        var (reports, reasons) = await admin.CountReportsAsync(start, end, listing.StatsTimeZone, ct).ConfigureAwait(false);
        var perDay = found?.Days.ToDictionary(d => d.Day, d => d.Searches);
        return TypedResults.Ok(new StatisticsResponse(
            period ?? StatisticsPeriod.Default,
            from,
            to,
            months,
            found is null ? null : new SearchTotals(found.HideBelow, found.Total, found.NoResult, found.Places, found.CountedFrom),
            [.. Enumerable.Range(0, to.DayNumber - from.DayNumber + 1).Select(from.AddDays).Select(d => new DayStatistics(
                d, perDay?.GetValueOrDefault(d), published.GetValueOrDefault(d), requests.GetValueOrDefault(d), rented.GetValueOrDefault(d), reports.GetValueOrDefault(d)))],
            [.. reasons.Select(r => new ReasonCount(r.Reason, r.Count))]));
    }
}

/// <summary>
/// The periods offered. Fixed ones on purpose: with free dates it would be easy to work out a hidden small number as the
/// difference of two overlapping periods.
/// </summary>
internal static class StatisticsPeriod
{
    public const string Default = "30d";

    /// <summary>Months with at least one complete day, newest first (<c>yyyy-MM</c>).</summary>
    public static IReadOnlyList<string> Months(DateOnly today, int kept)
    {
        var current = new DateOnly(today.Year, today.Month, 1);
        return [.. Enumerable.Range(0, kept).Select(i => current.AddMonths(-i)).Where(m => m < today).Select(m => m.ToString("yyyy-MM", CultureInfo.InvariantCulture))];
    }

    public static (DateOnly From, DateOnly To)? Parse(string period, DateOnly today, IReadOnlyList<string> months)
    {
        var yesterday = today.AddDays(-1);
        if (period is "7d" or "30d")
        {
            return (today.AddDays(period == "7d" ? -7 : -30), yesterday);
        }

        if (!months.Contains(period, StringComparer.Ordinal))
        {
            return null;
        }

        var first = DateOnly.ParseExact(period + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var last = first.AddMonths(1).AddDays(-1);
        return (first, last < yesterday ? last : yesterday);
    }
}

/// <summary>Null numbers are below <paramref name="HideBelow"/>; places below it are not listed. Days before <paramref name="CountedFrom"/> were not counted (null: none was).</summary>
internal sealed record SearchTotals(int HideBelow, long? Total, long? NoResult, IReadOnlyList<PlaceSearchesDto> Places, DateOnly? CountedFrom);

/// <summary><c>Searches</c> is null when hidden, or when the search counts are not available.</summary>
internal sealed record DayStatistics(DateOnly Day, long? Searches, int NewListings, int NewWanted, int Rented, int Reports);

internal sealed record ReasonCount(string Reason, int Count);

/// <summary><c>Searches</c> is null when Search.Api did not answer.</summary>
internal sealed record StatisticsResponse(
    string Period, DateOnly From, DateOnly To, IReadOnlyList<string> Months, SearchTotals? Searches, IReadOnlyList<DayStatistics> Days, IReadOnlyList<ReasonCount> ReportReasons);
