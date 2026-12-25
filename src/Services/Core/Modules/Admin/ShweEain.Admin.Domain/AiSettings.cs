namespace ShweEain.Admin.Domain;

/// <summary>What an administrator can change about AI help with ads (ADR-0027). Provider, model and key stay in the server's configuration.</summary>
public sealed record AiSettings(bool Enabled, int MonthlyBudgetUsd, int RequestsPerDay)
{
    /// <summary>Whole US dollars for everybody together.</summary>
    public static readonly AdRuleLimit MonthlyBudget = new(1, 100);

    /// <summary>For each member.</summary>
    public static readonly AdRuleLimit DailyRequests = new(1, 50);

    /// <exception cref="AdminDomainException"><c>settings.out_of_range</c>.</exception>
    public void Validate()
    {
        Check(MonthlyBudgetUsd, MonthlyBudget, "Monthly budget in US$");
        Check(RequestsPerDay, DailyRequests, "AI requests per member and day");
    }

    /// <summary>What differs from <paramref name="old"/>, for the audit log; null when nothing does.</summary>
    public string? ChangesFrom(AiSettings old)
    {
        ArgumentNullException.ThrowIfNull(old);
        var changes = new List<string>();
        void Add(string name, object before, object after)
        {
            if (!before.Equals(after))
            {
                changes.Add($"{name}: {before} → {after}");
            }
        }

        Add("AI help", old.Enabled ? "on" : "off", Enabled ? "on" : "off");
        Add("monthly budget in US$", old.MonthlyBudgetUsd, MonthlyBudgetUsd);
        Add("requests per member and day", old.RequestsPerDay, RequestsPerDay);
        return changes.Count == 0 ? null : string.Join("; ", changes);
    }

    private static void Check(int value, AdRuleLimit limit, string name)
    {
        if (value < limit.Min || value > limit.Max)
        {
            throw new AdminDomainException("settings.out_of_range", $"{name}: {limit.Min} to {limit.Max}.");
        }
    }
}

/// <summary>One saved set of AI settings. Rows are only added; the newest applies, and its ID is the revision.</summary>
public sealed class AiSettingsVersion
{
    private AiSettingsVersion()
    {
    }

    public long Id { get; private set; }

    public AiSettings Settings { get; private set; } = null!;

    public Guid ChangedBy { get; private set; }

    public DateTimeOffset ChangedAt { get; private set; }

    public static AiSettingsVersion Create(AiSettings settings, Guid changedBy, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.Validate();
        return new AiSettingsVersion { Settings = settings, ChangedBy = changedBy, ChangedAt = now };
    }
}
