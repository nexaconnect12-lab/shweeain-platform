using System.ComponentModel.DataAnnotations;
using ShweEain.Ai.Domain;

namespace ShweEain.Ai.Application;

/// <summary>Configuration section <c>Ai</c>. Without a key the help is off and the template in the app does the work.</summary>
public sealed class AiOptions
{
    public const string SectionName = "Ai";

    /// <summary>Provider that returns marked sample texts without any call (Development and Testing only).</summary>
    public const string SampleProvider = "Sample";

    [RegularExpression("^(Claude|Sample)$")]
    public string Provider { get; set; } = "Claude";

    /// <summary>A secret: user-secrets or the environment, never appsettings.json.</summary>
    public string? ApiKey { get; set; }

    [Required]
    [StringLength(AiRequest.MaxModelLength)]
    public string Model { get; set; } = "claude-opus-5-6";

    /// <summary>The model's prices. The budget is only as right as these: change them together with the model.</summary>
    [Range(0.01, 1000)]
    public decimal InputUsdPerMillion { get; set; } = 4;

    [Range(0.01, 1000)]
    public decimal OutputUsdPerMillion { get; set; } = 20;

    [RegularExpression("^(low|medium|high)$")]
    public string Effort { get; set; } = "medium";

    /// <summary>Includes the model's thinking.</summary>
    [Range(1000, 32_000)]
    public int MaxOutputTokens { get; set; } = 8000;

    /// <summary>Below the gateway's 100 seconds.</summary>
    [Range(5, 95)]
    public int TimeoutSeconds { get; set; } = 90;

    [Range(1, 100)]
    public int MaxConcurrent { get; set; } = 4;

    [Range(1, 1000)]
    public int RequestsPerMinute { get; set; } = 10;

    /// <summary>Days and months of the limits.</summary>
    [Required]
    public string TimeZone { get; set; } = "Asia/Singapore";

    /// <summary>Until an administrator saves other values in the portal.</summary>
    public bool Enabled { get; set; } = true;

    [Range(1, 100)]
    public int MonthlyBudgetUsd { get; set; } = 5;

    [Range(1, 50)]
    public int RequestsPerDay { get; set; } = 5;

    public AiPrice Price => new(InputUsdPerMillion, OutputUsdPerMillion);
}

/// <summary>The limits in force (the portal's, else the configured ones).</summary>
public sealed record AiLimits(bool Enabled, int MonthlyBudgetUsd, int RequestsPerDay);

public interface IAiLimits
{
    Task<AiLimits> CurrentAsync(CancellationToken cancellationToken);
}

/// <summary>Whether a text holds contact details, a link or a unit number.</summary>
public interface IAiTextScreen
{
    bool HasContactDetails(params string?[] texts);
}

public sealed record AiPrompt(string System, string User, IReadOnlyList<string> Fields, int MaxOutputTokens);

/// <param name="Fields">The texts by field name; null when the answer cannot be used (refused, cut off, wrong shape).</param>
public sealed record AiReply(IReadOnlyDictionary<string, string>? Fields, int InputTokens, int OutputTokens);

/// <summary>No answer. <see cref="MayBeCharged"/>: it is not known whether the provider worked on it.</summary>
public sealed class AiProviderException(string message, bool mayBeCharged, Exception? inner = null) : Exception(message, inner)
{
    public bool MayBeCharged { get; } = mayBeCharged;
}

/// <summary>The provider abstraction (agreement §9): one prompt in, named texts out.</summary>
public interface IAiTextProvider
{
    bool IsConfigured { get; }

    /// <exception cref="AiProviderException">No answer came.</exception>
    Task<AiReply> GenerateAsync(AiPrompt prompt, CancellationToken cancellationToken);
}

public sealed record AiUsage(int Requests, long CostMicros);

public interface IAiRequestRepository
{
    /// <summary>One reservation at a time, until the transaction ends.</summary>
    Task LockAsync(CancellationToken cancellationToken);

    /// <summary>The member's requests since then, without failed ones.</summary>
    Task<int> CountAsync(Guid userId, DateTimeOffset since, CancellationToken cancellationToken);

    Task<AiUsage> UsageAsync(DateTimeOffset since, CancellationToken cancellationToken);

    Task<AiRequest?> FindAsync(Guid id, CancellationToken cancellationToken);

    void Add(AiRequest request);

    /// <summary>Removes the member from their requests; the costs stay.</summary>
    Task ForgetAsync(Guid userId, CancellationToken cancellationToken);

    Task<int> EraseBeforeAsync(DateTimeOffset before, CancellationToken cancellationToken);
}

public interface IAiUnitOfWork
{
    Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken);
}
