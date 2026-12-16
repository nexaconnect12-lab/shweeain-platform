using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace ShweEain.BuildingBlocks.Hosting;

/// <summary>
/// Accepts a valid incoming <c>X-Correlation-Id</c> or generates one, then makes it available to the
/// request pipeline, downstream calls (it is written back to the request headers so the gateway forwards it),
/// the response, traces and log scopes (API_DESIGN.md §3).
/// </summary>
public sealed partial class CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
{
    public const string HeaderName = "X-Correlation-Id";
    internal const string ItemKey = "ShweEain.CorrelationId";

    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var incoming = context.Request.Headers[HeaderName].ToString();
        var correlationId = IsValid(incoming) ? incoming : Guid.NewGuid().ToString("N");

        context.Request.Headers[HeaderName] = correlationId;
        context.Items[ItemKey] = correlationId;
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = correlationId;
            return Task.CompletedTask;
        });
        Activity.Current?.SetTag("correlation.id", correlationId);

        using (logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = correlationId }))
        {
            await next(context).ConfigureAwait(false);
        }
    }

    /// <summary>Only short, safe identifiers are accepted, so callers cannot inject log or header content.</summary>
    internal static bool IsValid(string? value) => !string.IsNullOrEmpty(value) && ValidPattern().IsMatch(value);

    [GeneratedRegex(@"\A[A-Za-z0-9._-]{1,64}\z")]
    private static partial Regex ValidPattern();
}

public static class CorrelationId
{
    /// <summary>The correlation ID of the current request, or <c>null</c> outside the middleware.</summary>
    public static string? Get(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Items.TryGetValue(CorrelationIdMiddleware.ItemKey, out var value) ? value as string : null;
    }
}
