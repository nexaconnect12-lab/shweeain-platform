using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.Logging;
using ShweEain.Profile.Application;

namespace ShweEain.Profile.Infrastructure;

/// <summary>Answers through Meta's WhatsApp Cloud API. The log never contains a number, a text or the token.</summary>
internal sealed partial class CloudApiWhatsAppReplies(HttpClient http, WhatsAppOptions options, ILogger<CloudApiWhatsAppReplies> logger) : IWhatsAppReplies
{
    public bool IsAvailable => options.Enabled && options.AccessToken.Length > 0;

    public Task SendAsync(WhatsAppMessage answered, string text, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(answered);
        var body = Body(answered.Number is { } number ? ("to", "+" + number) : ("recipient", answered.UserId ?? string.Empty), "text");
        body["text"] = new { preview_url = false, body = text };
        return PostAsync(body, cancellationToken);
    }

    public Task AskForNumberAsync(string userId, string text, CancellationToken cancellationToken)
    {
        var body = Body(("recipient", userId), "interactive");
        body["interactive"] = new { type = "request_contact_info", body = new { text }, action = new { name = "request_contact_info" } };
        return PostAsync(body, cancellationToken);
    }

    private static Dictionary<string, object> Body((string Key, string Value) to, string type) => new(StringComparer.Ordinal)
    {
        ["messaging_product"] = "whatsapp",
        ["recipient_type"] = "individual",
        [to.Key] = to.Value,
        ["type"] = type,
    };

    private async Task PostAsync(Dictionary<string, object> body, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(options.GraphUrl), $"{Uri.EscapeDataString(options.PhoneNumberId)}/messages"))
            {
                Content = JsonContent.Create(body),
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.AccessToken);
            using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                LogRefused(logger, (int)response.StatusCode);
            }
        }
        catch (Exception e) when (e is HttpRequestException || (e is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            LogFailed(logger, e.GetType().Name);
        }
    }

    [LoggerMessage(EventId = 1201, Level = LogLevel.Warning, Message = "WhatsApp refused an answer: HTTP {Status}")]
    private static partial void LogRefused(ILogger logger, int status);

    [LoggerMessage(EventId = 1202, Level = LogLevel.Warning, Message = "WhatsApp could not be reached for an answer: {Error}")]
    private static partial void LogFailed(ILogger logger, string error);
}
