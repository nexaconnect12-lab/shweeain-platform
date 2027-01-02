using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using ShweEain.Admin.Application;
using ShweEain.Admin.Domain;
using ShweEain.BuildingBlocks.Hosting.Security;
using ShweEain.Core.Api.Listings;
using ShweEain.Core.Api.Profile;
using ShweEain.Media.Application;
using ShweEain.Media.Domain;

namespace ShweEain.Core.Api.Admin;

/// <summary>
/// The website's feedback form (<c>POST /feedback/v1</c>, a form with an optional picture, no sign-in) and the staff's
/// list of what came in (<c>/admin/v1/feedback</c>).
/// </summary>
internal static class FeedbackEndpoints
{
    private const string WritePolicy = "feedback-write";

    /// <summary>The text (Myanmar letters, three bytes each), the other fields and what a form adds around them.</summary>
    private const int OtherBytes = 32 * 1024;

    /// <summary>A screenshot may be a small cut-out, unlike a photo of a room.</summary>
    private const int MinShortEdge = 40;

    public static WebApplicationBuilder AddFeedback(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddOptions<FeedbackOptions>().Bind(builder.Configuration.GetSection(FeedbackOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
        builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<FeedbackOptions>>().Value);
        builder.Services.AddRateLimiter(limiter => limiter.AddPolicy(WritePolicy, c =>
        {
            var o = c.RequestServices.GetRequiredService<FeedbackOptions>();
            return DraftEndpoints.PerMinuteAndDay(c, "fb", o.PerVisitorPerMinute, o.PerVisitorPerDay);
        }));
        return builder;
    }

    public static IEndpointRouteBuilder MapFeedbackEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/feedback/v1", WriteAsync).WithTags("Feedback").AllowAnonymous().RequireRateLimiting(WritePolicy).WithName("SendFeedback");

        var staff = app.MapAdminGroup("/feedback", "Feedback");
        staff.MapGet("/", (FeedbackService feedback, string? status, string? cursor, CancellationToken ct) => AdminEndpoints.HandleAsync(async () =>
        {
            if ((status is null ? FeedbackStatus.New : AdminCodes.Parse<FeedbackStatus>(status)) is not { } parsed)
            {
                return AdminEndpoints.Invalid("status", "status is new or done.");
            }

            var page = await feedback.ListAsync(parsed, cursor, ct).ConfigureAwait(false);
            return TypedResults.Ok(new FeedbackPageResponse([.. page.Items.Select(FeedbackResponse.From)], page.NextCursor));
        })).RequirePermission(Permissions.ReportsView).WithName("ListFeedback");
        staff.MapGet("/{id:guid}", (Guid id, FeedbackService feedback, CancellationToken ct) => AdminEndpoints.HandleAsync(async () =>
            One(await feedback.GetAsync(id, ct).ConfigureAwait(false)))).RequirePermission(Permissions.ReportsView).WithName("GetFeedback");
        staff.MapGet("/{id:guid}/screenshot", async (Guid id, HttpContext http, FeedbackService feedback, CancellationToken ct) =>
        {
            http.Response.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox";
            http.Response.Headers.XContentTypeOptions = "nosniff";
            return await feedback.GetScreenshotAsync(id, ct).ConfigureAwait(false) is { } jpeg
                ? Results.Bytes(jpeg, MediaService.JpegContentType)
                : NotFound();
        }).RequirePermission(Permissions.ReportsView).WithName("GetFeedbackScreenshot");
        staff.MapPost("/{id:guid}/done", (Guid id, ICurrentUser user, HttpContext http, FeedbackService feedback, CancellationToken ct) => AdminEndpoints.HandleAsync(async () =>
            One(await feedback.MarkDoneAsync(AdminEndpoints.Actor(user, http), id, ct).ConfigureAwait(false)))).RequirePermission(Permissions.ReportsHandle).WithName("MarkFeedbackDone");
        staff.MapPost("/{id:guid}/delete", (Guid id, ICurrentUser user, HttpContext http, FeedbackService feedback, CancellationToken ct) => AdminEndpoints.HandleAsync(async () =>
            await feedback.DeleteAsync(AdminEndpoints.Actor(user, http), id, ct).ConfigureAwait(false) ? TypedResults.NoContent() : NotFound()))
            .RequirePermission(Permissions.ReportsHandle).WithName("DeleteFeedback");
        return app;
    }

    private static async Task<IResult> WriteAsync(
        HttpContext http, FeedbackService feedback, FeedbackOptions options, IImageProcessor images, ImageProcessingGate gate, MediaOptions media, CancellationToken cancellationToken)
    {
        var request = http.Request;
        http.Response.Headers.CacheControl = "no-store";
        if (request.ContentType?.StartsWith("multipart/form-data;", StringComparison.OrdinalIgnoreCase) != true)
        {
            return ProfileEndpoints.Problem(StatusCodes.Status415UnsupportedMediaType, "feedback.unsupported_type", "Send a form (multipart/form-data).");
        }

        var most = options.MaxScreenshotBytes + OtherBytes;
        if (request.ContentLength > most)
        {
            return TooLarge(options);
        }

        if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
        {
            limit.MaxRequestBodySize = most;
        }

        IFormCollection form;
        try
        {
            form = await request.ReadFormAsync(new FormOptions { MultipartBodyLengthLimit = most, ValueCountLimit = 10, ValueLengthLimit = OtherBytes }, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is InvalidDataException or BadHttpRequestException)
        {
            return ex is BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge }
                ? TooLarge(options)
                : ProfileEndpoints.Problem(StatusCodes.Status400BadRequest, "feedback.invalid_request", "The form could not be read.");
        }

        if (AdminCodes.Parse<FeedbackTopic>(form["topic"].ToString()) is not { } topic)
        {
            return AdminEndpoints.Invalid("topic", "topic is problem, idea or other.");
        }

        // A browser sends an empty file when none was chosen.
        var file = form.Files.GetFile("screenshot") is { Length: > 0 } chosen ? chosen : null;
        if (file?.Length > options.MaxScreenshotBytes)
        {
            return TooLarge(options);
        }

        async Task<byte[]> Clean(CancellationToken ct)
        {
            using var buffer = new MemoryStream();
            await file!.CopyToAsync(buffer, ct).ConfigureAwait(false);
            var bytes = buffer.ToArray();
            var rules = new MediaOptions { MaxPixels = media.MaxPixels, MaxDecodedPixels = media.MaxDecodedPixels, JpegQuality = media.JpegQuality, MinShortEdge = MinShortEdge };
            var image = await gate.RunAsync(() => images.Process(bytes, rules), ct).ConfigureAwait(false);
            return image.Variants.Single(v => v.Name == PhotoVariant.Large).Jpeg;
        }

        return await AdminEndpoints.HandleAsync(async () =>
        {
            try
            {
                var written = new NewFeedback(topic, form["text"], form["email"], form["language"]);
                await feedback.WriteAsync(written, file is null ? null : Clean, cancellationToken).ConfigureAwait(false);
                return TypedResults.StatusCode(StatusCodes.Status201Created);
            }
            catch (MediaDomainException ex)
            {
                return ProfileEndpoints.Problem(ex.Code == "media.busy" ? StatusCodes.Status503ServiceUnavailable : StatusCodes.Status422UnprocessableEntity, ex.Code, ex.Message);
            }
        }).ConfigureAwait(false);
    }

    private static IResult One(Feedback? found) => found is null ? NotFound() : TypedResults.Ok(FeedbackResponse.From(found));

    private static ProblemHttpResult NotFound() => AdminEndpoints.NotFound("feedback.not_found", "Feedback not found.");

    private static ProblemHttpResult TooLarge(FeedbackOptions options) =>
        ProfileEndpoints.Problem(StatusCodes.Status413PayloadTooLarge, "feedback.screenshot_too_large", $"A screenshot may be at most {options.MaxScreenshotBytes / (1024 * 1024)} MB.");
}

internal sealed record FeedbackPageResponse(IReadOnlyList<FeedbackResponse> Items, string? NextCursor);

internal sealed record FeedbackResponse(
    Guid Id, string Topic, string Text, string? Email, string Language, bool HasScreenshot, DateTimeOffset CreatedAt, string Status, Guid? DoneBy, DateTimeOffset? DoneAt)
{
    public static FeedbackResponse From(Feedback f) => new(
        f.Id, AdminCodes.Of(f.Topic), f.Text, f.Email, f.Language, f.HasScreenshot, f.CreatedAt, AdminCodes.Of(f.Status), f.DoneBy, f.DoneAt);
}
