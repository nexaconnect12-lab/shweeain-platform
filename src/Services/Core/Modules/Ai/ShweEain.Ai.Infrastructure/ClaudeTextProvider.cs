using System.Net;
using System.Text.Json;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Messages;
using ShweEain.Ai.Application;

namespace ShweEain.Ai.Infrastructure;

/// <summary>
/// Claude through the official SDK (ADR-0027). One call, no automatic retries and no second model, so the cost of a request
/// is known in advance. Neither the prompt nor the answer is logged.
/// </summary>
internal sealed class ClaudeTextProvider : IAiTextProvider, IDisposable
{
    private readonly AiOptions _options;
    private readonly AnthropicClient? _client;

    public ClaudeTextProvider(AiOptions options, HttpClient? http = null)
    {
        _options = options;
        if (string.IsNullOrWhiteSpace(options.ApiKey))
        {
            return; // never a key or sign-in the SDK might find by itself
        }

        _client = http is null
            ? new AnthropicClient { ApiKey = options.ApiKey, MaxRetries = 0, Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds) }
            : new AnthropicClient { ApiKey = options.ApiKey, MaxRetries = 0, Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds), HttpClient = http };
    }

    public bool IsConfigured => _client is not null;

    public async Task<AiReply> GenerateAsync(AiPrompt prompt, CancellationToken cancellationToken)
    {
        var client = _client ?? throw new AiProviderException("No API key is configured.", mayBeCharged: false);
        Message message;
        try
        {
            message = await client.Messages.Create(new MessageCreateParams
            {
                Model = _options.Model,
                MaxTokens = prompt.MaxOutputTokens,
                System = prompt.System,
                Messages = [new UserMessageParam { Content = prompt.User }],
                OutputConfig = new OutputConfig
                {
                    Effort = _options.Effort switch { "low" => Effort.Low, "high" => Effort.High, _ => Effort.Medium },
                    Format = new JsonOutputFormat { Schema = Schema(prompt.Fields) },
                },
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (AnthropicApiException ex)
        {
            // A refused request (4xx) or an overloaded provider (503, 529) did no work; after other errors we cannot know.
            throw new AiProviderException($"The provider answered {(int)ex.StatusCode}.", (int)ex.StatusCode >= 500 && ex.StatusCode != HttpStatusCode.ServiceUnavailable && (int)ex.StatusCode != 529, ex);
        }
        catch (Exception ex) when (ex is AnthropicException or HttpRequestException or OperationCanceledException)
        {
            throw new AiProviderException("No answer from the provider.", mayBeCharged: true, ex);
        }

        var usage = message.Usage;
        var input = usage.InputTokens + (usage.CacheCreationInputTokens ?? 0) + (usage.CacheReadInputTokens ?? 0);
        return new AiReply(message.StopReason == "end_turn" ? Parse(message, prompt.Fields) : null, (int)input, (int)usage.OutputTokens);
    }

    public void Dispose() => (_client as IDisposable)?.Dispose();

    private static Dictionary<string, string>? Parse(Message message, IReadOnlyList<string> fields)
    {
        if (message.Content.Select(b => b.Value).OfType<TextBlock>().LastOrDefault() is not { } block)
        {
            return null;
        }

        try
        {
            using var json = JsonDocument.Parse(block.Text);
            var texts = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var field in fields)
            {
                if (json.RootElement.ValueKind != JsonValueKind.Object || !json.RootElement.TryGetProperty(field, out var value) || value.ValueKind != JsonValueKind.String)
                {
                    return null;
                }

                texts[field] = value.GetString()!;
            }

            return texts;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static Dictionary<string, JsonElement> Schema(IReadOnlyList<string> fields) => new(StringComparer.Ordinal)
    {
        ["type"] = JsonSerializer.SerializeToElement("object"),
        ["properties"] = JsonSerializer.SerializeToElement(fields.ToDictionary(f => f, _ => new { type = "string" }, StringComparer.Ordinal)),
        ["required"] = JsonSerializer.SerializeToElement(fields),
        ["additionalProperties"] = JsonSerializer.SerializeToElement(false),
    };
}
