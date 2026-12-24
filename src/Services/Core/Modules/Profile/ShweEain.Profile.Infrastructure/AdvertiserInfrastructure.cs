using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using ShweEain.Profile.Application;

namespace ShweEain.Profile.Infrastructure;

/// <summary>
/// Declaration versions embedded in the assembly (<c>Declarations/advertiser-declarations.json</c>), checked once at
/// start: versions ascending and unique, effective dates ascending, every item with an ID and both languages.
/// </summary>
internal sealed class EmbeddedDeclarationCatalog : IDeclarationCatalog
{
    public const string ResourceName = "ShweEain.Profile.Declarations.json";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public EmbeddedDeclarationCatalog()
        : this(Load())
    {
    }

    internal EmbeddedDeclarationCatalog(IReadOnlyList<DeclarationSet> versions)
    {
        Validate(versions);
        Versions = versions;
    }

    public IReadOnlyList<DeclarationSet> Versions { get; }

    public DeclarationSet Current(DateTimeOffset now)
    {
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        return Versions.LastOrDefault(v => v.EffectiveFrom <= today)
            ?? throw new InvalidOperationException("No advertiser declarations are in force yet; check Declarations/advertiser-declarations.json.");
    }

    private static List<DeclarationSet> Load()
    {
        using var stream = typeof(EmbeddedDeclarationCatalog).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException("The advertiser declarations resource is missing.");
        var file = JsonSerializer.Deserialize<FileModel>(stream, Json) ?? throw new InvalidOperationException("The advertiser declarations file is empty.");
        return [.. file.Versions.Select(v => new DeclarationSet(
            v.Version,
            DateOnly.ParseExact(v.EffectiveFrom, "yyyy-MM-dd", CultureInfo.InvariantCulture),
            [.. v.Items.Select(i => new DeclarationItem(i.Id, i.My, i.En))]))];
    }

    internal static void Validate(IReadOnlyList<DeclarationSet> versions)
    {
        if (versions.Count == 0)
        {
            throw new InvalidOperationException("At least one declaration version is required.");
        }

        for (var i = 0; i < versions.Count; i++)
        {
            var v = versions[i];
            if (v.Version <= 0 || (i > 0 && (v.Version <= versions[i - 1].Version || v.EffectiveFrom < versions[i - 1].EffectiveFrom)))
            {
                throw new InvalidOperationException("Declaration versions must be positive and ascending, with ascending effective dates.");
            }

            if (v.Items.Count == 0
                || v.Items.Any(item => string.IsNullOrWhiteSpace(item.Id) || string.IsNullOrWhiteSpace(item.TextEn) || string.IsNullOrWhiteSpace(item.TextMy))
                || v.Items.Select(item => item.Id).Distinct(StringComparer.Ordinal).Count() != v.Items.Count)
            {
                throw new InvalidOperationException($"Declaration version {v.Version} needs items with unique IDs and text in both languages.");
            }
        }
    }

    private sealed record FileModel(IReadOnlyList<VersionModel> Versions);

    private sealed record VersionModel(int Version, string EffectiveFrom, IReadOnlyList<ItemModel> Items);

    private sealed record ItemModel(string Id, string En, string My);
}

/// <summary>
/// Development only (<c>Advertiser:DevelopmentCodeLog</c>): writes the code to the log instead of sending it, so the
/// flow can be tried locally without an SMS provider. The contact value is masked; the code is valid for minutes.
/// </summary>
internal sealed partial class DevelopmentLogCodeSender(ILogger<DevelopmentLogCodeSender> logger) : IVerificationCodeSender
{
    public bool IsAvailable => true;

    public Task SendAsync(VerificationMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        LogCode(logger, message.Kind.ToString(), Mask(message.Value), message.Code);
        return Task.CompletedTask;
    }

    internal static string Mask(string value) => value.Length <= 4 ? "****" : new string('*', value.Length - 4) + value[^4..];

    [LoggerMessage(EventId = 1200, Level = LogLevel.Warning, Message = "DEVELOPMENT ONLY - verification code for {Kind} {Contact}: {Code} (not sent; no SMS provider, D-09)")]
    private static partial void LogCode(ILogger logger, string kind, string contact, string code);
}

/// <summary>The default outside Development until a provider is chosen (D-09): no code can be sent.</summary>
internal sealed class UnavailableCodeSender : IVerificationCodeSender
{
    public bool IsAvailable => false;

    public Task SendAsync(VerificationMessage message, CancellationToken cancellationToken) =>
        throw new VerificationUnavailableException("No verification code provider is configured.");
}
