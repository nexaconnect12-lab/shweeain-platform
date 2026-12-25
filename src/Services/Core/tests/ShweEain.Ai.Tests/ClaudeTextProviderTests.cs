using System.Net;
using System.Text;
using System.Text.Json;
using ShweEain.Ai.Application;
using ShweEain.Ai.Infrastructure;

namespace ShweEain.Ai.Tests;

/// <summary>The adapter against a fake HTTP handler: no network, no key, no cost.</summary>
public sealed class ClaudeTextProviderTests
{
    private static readonly AiPrompt Prompt = new("the rules", "the answers", ["titleEn"], 8000);

    [Fact]
    public async Task The_request_names_the_model_the_limit_and_the_texts_wanted()
    {
        var http = new Handler(HttpStatusCode.OK, Answer("end_turn", """{"titleEn":"Room for rent"}"""));
        var reply = await Provider(http).GenerateAsync(Prompt, CancellationToken.None);

        Assert.Equal("Room for rent", reply.Fields!["titleEn"]);
        Assert.Equal((120, 45), (reply.InputTokens, reply.OutputTokens));
        using var body = JsonDocument.Parse(Assert.Single(http.Bodies));
        Assert.Equal("claude-opus-5-6", body.RootElement.GetProperty("model").GetString());
        Assert.Equal(8000, body.RootElement.GetProperty("max_tokens").GetInt32());
        Assert.Equal("the rules", body.RootElement.GetProperty("system").GetString());
        var output = body.RootElement.GetProperty("output_config");
        Assert.Equal("medium", output.GetProperty("effort").GetString());
        var schema = output.GetProperty("format").GetProperty("schema");
        Assert.Equal("titleEn", schema.GetProperty("required")[0].GetString());
        Assert.False(schema.GetProperty("additionalProperties").GetBoolean());
        Assert.False(body.RootElement.TryGetProperty("temperature", out _));
        Assert.False(body.RootElement.TryGetProperty("thinking", out _));
    }

    [Theory]
    [InlineData("refusal", """{"titleEn":"Room"}""")]
    [InlineData("max_tokens", """{"titleEn":"Ro""")]
    [InlineData("schema_enforcement_failed", "Room")]
    [InlineData("end_turn", "not json")]
    [InlineData("end_turn", """{"other":"Room"}""")]
    public async Task An_unusable_answer_still_reports_its_cost(string stopReason, string text)
    {
        var reply = await Provider(new Handler(HttpStatusCode.OK, Answer(stopReason, text))).GenerateAsync(Prompt, CancellationToken.None);
        Assert.Null(reply.Fields);
        Assert.Equal((120, 45), (reply.InputTokens, reply.OutputTokens));
    }

    [Theory]
    [InlineData(400, false)]
    [InlineData(401, false)]
    [InlineData(429, false)]
    [InlineData(500, true)]
    [InlineData(503, false)]
    [InlineData(529, false)]
    public async Task Errors_are_not_repeated_and_say_whether_they_may_have_cost_something(int status, bool mayBeCharged)
    {
        var http = new Handler((HttpStatusCode)status, """{"type":"error","error":{"type":"api_error","message":"no"}}""");
        var error = await Assert.ThrowsAsync<AiProviderException>(() => Provider(http).GenerateAsync(Prompt, CancellationToken.None));
        Assert.Equal(mayBeCharged, error.MayBeCharged);
        Assert.Single(http.Bodies);
    }

    [Fact]
    public async Task A_lost_connection_or_a_timeout_may_have_cost_something()
    {
        foreach (var failure in new Exception[] { new HttpRequestException("reset"), new TaskCanceledException() })
        {
            var http = new Handler(HttpStatusCode.OK, string.Empty) { Failure = failure };
            Assert.True((await Assert.ThrowsAsync<AiProviderException>(() => Provider(http).GenerateAsync(Prompt, CancellationToken.None))).MayBeCharged);
            Assert.Single(http.Bodies);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public void Without_a_key_it_is_not_configured(string? key)
    {
        using var provider = new ClaudeTextProvider(new AiOptions { ApiKey = key });
        Assert.False(provider.IsConfigured);
    }

    private static ClaudeTextProvider Provider(Handler http) => new(new AiOptions { ApiKey = "test-not-a-key" }, new HttpClient(http));

    private static string Answer(string stopReason, string text) => JsonSerializer.Serialize(new
    {
        id = "msg_test",
        type = "message",
        role = "assistant",
        model = "claude-opus-5-6",
        content = new object[] { new { type = "thinking", thinking = "", signature = "s" }, new { type = "text", text } },
        stop_reason = stopReason,
        stop_sequence = (string?)null,
        usage = new { input_tokens = 120, output_tokens = 45, cache_creation_input_tokens = 0, cache_read_input_tokens = 0 },
    });

    private sealed class Handler(HttpStatusCode status, string answer) : HttpMessageHandler
    {
        public List<string> Bodies { get; } = [];

        public Exception? Failure { get; init; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Bodies.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
            return Failure is not null ? throw Failure : new HttpResponseMessage(status) { Content = new StringContent(answer, Encoding.UTF8, "application/json") };
        }
    }
}
