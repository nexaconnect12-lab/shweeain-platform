using System.Net;
using System.Text.Json;
using Npgsql;
using ShweEain.Testing;

namespace ShweEain.Core.IntegrationTests;

/// <summary>Errors inside the app: counted without saying whose phone it was, read by staff, erased 90 days after the last one.</summary>
public sealed partial class AdminApiTests
{
    private const string AppErrorPath = "/admin/v1/app-errors";

    private const string Trace = """
        *** *** *** *** *** *** *** *** *** *** *** *** *** *** *** ***
        os: android arch: arm64 comp: yes sim: no
        build_id: '0123456789abcdef'
        #00 abs 00000000004a2b10 virt 00000000004a2b10 _kDartIsolateSnapshotInstructions+0x1e2b10
        <asynchronous suspension>
        """;

    [Fact]
    public async Task An_app_error_is_counted_read_by_staff_only_and_erased_90_days_after_the_last_one() => await WithAppErrorsAsync(async () =>
    {
        Assert.Equal(HttpStatusCode.NoContent, await AppErrorAsync(page: "/search/listing/:id"));
        _clock.Now = _clock.Now.AddMinutes(5);
        // The same place in the program, from another page; a signed-in phone is not recorded either.
        Assert.Equal(HttpStatusCode.NoContent, await AppErrorAsync(page: "/saved", token: User().Token));
        Assert.Equal(HttpStatusCode.NoContent, await AppErrorAsync(build: 31));
        Assert.Equal(HttpStatusCode.NoContent, await AppErrorAsync(platform: "ios", trace: "#0      _Detail.build (package:shweeain_mobile/features/search/ui/listing_detail_page.dart:120:9)\n#1      new Future.<anonymous closure> (dart:async/future.dart:10)"));

        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, AppErrorPath, null)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Get, AppErrorPath, User().Token)).Status);
        var items = (await SendAsync(HttpMethod.Get, AppErrorPath, TestTokens.Admin(Guid.CreateVersion7(), ["support"]))).Body.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(3, items.Count);
        var twice = Assert.Single(items, i => i.GetProperty("count").GetInt64() == 2);
        Assert.Equal(("android", 30, "type_error", "/search/listing/:id"),
            (twice.GetProperty("platform").GetString(), twice.GetProperty("build").GetInt32(), twice.GetProperty("kind").GetString(), twice.GetProperty("page").GetString()));
        Assert.Equal(TimeSpan.FromMinutes(5), twice.GetProperty("lastSeen").GetDateTimeOffset() - twice.GetProperty("firstSeen").GetDateTimeOffset());
        Assert.Contains("_kDartIsolateSnapshotInstructions+0x1e2b10", twice.GetProperty("trace").GetString(), StringComparison.Ordinal);

        await Assert.ThrowsAsync<PostgresException>(() => db.ExecuteAsync("shweeain_core", "UPDATE admin.app_error SET trace = 'x'"));

        _clock.Now = _clock.Now.AddDays(89);
        await RetainAsync();
        Assert.Equal(3L, await db.ScalarAsync<long>("admin", "SELECT count(*) FROM admin.app_error"));
        Assert.Equal(HttpStatusCode.NoContent, await AppErrorAsync());
        _clock.Now = _clock.Now.AddDays(2);
        Assert.Equal(2, (await RetainAsync()).AppErrors);
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", "SELECT count(*) FROM admin.app_error"));
    });

    [Theory]
    [InlineData("windows", 30, "type_error", "/saved", "")]
    [InlineData("android", 0, "type_error", "/saved", "")]
    [InlineData("android", 30, "Call Ko Aung", "/saved", "")]
    [InlineData("android", 30, "type_error", "/search/listing/0191", "")]
    [InlineData("android", 30, "type_error", "/saved", "FormatException: my message to Ma Hla")]
    public async Task Anything_else_than_an_error_report_is_refused(string platform, int build, string kind, string page, string line) => await WithAppErrorsAsync(async () =>
    {
        var status = await AppErrorAsync(platform, build, kind, page, line.Length == 0 ? Trace : $"{Trace}\n{line}");
        Assert.InRange((int)status, 400, 422);
        Assert.Equal(0L, await db.ScalarAsync<long>("admin", "SELECT count(*) FROM admin.app_error"));
    });

    [Fact]
    public async Task A_flood_of_new_app_errors_is_not_stored_but_known_ones_still_count() => await WithAppErrorsAsync(async () =>
    {
        _settings["AppErrors:NewPerDay"] = "2";
        foreach (var build in Enumerable.Range(1, 3).Append(1))
        {
            Assert.Equal(HttpStatusCode.NoContent, await AppErrorAsync(build: build));
        }

        Assert.Equal(2L, await db.ScalarAsync<long>("admin", "SELECT count(*) FROM admin.app_error"));
        Assert.Equal(3L, await db.ScalarAsync<long>("admin", "SELECT sum(count)::bigint FROM admin.app_error"));
    });

    private async Task<HttpStatusCode> AppErrorAsync(string platform = "android", int build = 30, string kind = "type_error", string page = "/saved", string trace = Trace, string? token = null) =>
        (await SendAsync(HttpMethod.Post, "/feedback/v1/app-errors", token, JsonSerializer.Serialize(new { platform, build, kind, page, trace }))).Status;

    private async Task WithAppErrorsAsync(Func<Task> test)
    {
        await db.ExecuteAsync("admin", "DELETE FROM admin.app_error");
        try
        {
            await test();
        }
        finally
        {
            await db.ExecuteAsync("admin", "DELETE FROM admin.app_error");
        }
    }
}
