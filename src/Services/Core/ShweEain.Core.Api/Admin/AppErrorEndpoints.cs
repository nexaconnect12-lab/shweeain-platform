using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using ShweEain.Admin.Application;
using ShweEain.Admin.Domain;
using ShweEain.BuildingBlocks.Hosting.Security;
using ShweEain.Core.Api.Listings;

namespace ShweEain.Core.Api.Admin;

/// <summary>
/// Errors inside the app: <c>POST /feedback/v1/app-errors</c> (no sign-in; the app sends no token, so nothing says whose
/// phone it was) and the staff's list (<c>GET /admin/v1/app-errors</c>).
/// </summary>
internal static class AppErrorEndpoints
{
    private const string WritePolicy = "app-error-write";
    private const int MaxBodyBytes = 32 * 1024;

    public static WebApplicationBuilder AddAppErrors(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddOptions<AppErrorOptions>().Bind(builder.Configuration.GetSection(AppErrorOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
        builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<AppErrorOptions>>().Value);
        builder.Services.AddRateLimiter(limiter => limiter.AddPolicy(WritePolicy, c =>
        {
            var o = c.RequestServices.GetRequiredService<AppErrorOptions>();
            return DraftEndpoints.PerMinuteAndDay(c, "ae", o.PerVisitorPerMinute, o.PerVisitorPerDay);
        }));
        return builder;
    }

    public static IEndpointRouteBuilder MapAppErrorEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/feedback/v1/app-errors", (AppErrorRequest body, AppErrorService errors, HttpContext http, CancellationToken ct) => AdminEndpoints.HandleAsync(async () =>
        {
            http.Response.Headers.CacheControl = "no-store";
            if (AdminCodes.Parse<AppPlatform>(body.Platform) is not { } platform)
            {
                return AdminEndpoints.Invalid("platform", "platform is android or ios.");
            }

            await errors.ReportAsync(platform, body.Build, body.Kind, body.Page, body.Trace, ct).ConfigureAwait(false);
            return TypedResults.NoContent();
        })).WithTags("Feedback").AllowAnonymous().RequireRateLimiting(WritePolicy).WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes)).WithName("ReportAppError");

        app.MapAdminGroup("/app-errors", "Feedback").MapGet("/", (AppErrorService errors, CancellationToken ct) => AdminEndpoints.HandleAsync(async () =>
            TypedResults.Ok(new AppErrorListResponse([.. (await errors.ListAsync(ct).ConfigureAwait(false)).Select(AppErrorResponse.From)]))))
            .RequirePermission(Permissions.ReportsView).WithName("ListAppErrors");
        return app;
    }
}

internal sealed record AppErrorRequest(string? Platform, int Build, string? Kind, string? Page, string? Trace);

internal sealed record AppErrorListResponse(IReadOnlyList<AppErrorResponse> Items);

internal sealed record AppErrorResponse(Guid Id, string Platform, int Build, string Kind, string Page, string Trace, long Count, DateTimeOffset FirstSeen, DateTimeOffset LastSeen)
{
    public static AppErrorResponse From(AppError e) => new(e.Id, AdminCodes.Of(e.Platform), e.Build, e.Kind, e.Page, e.Trace, e.Count, e.FirstSeen, e.LastSeen);
}
