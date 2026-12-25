using System.Text;
using ShweEain.Ai.Domain;

namespace ShweEain.Ai.Application;

/// <param name="RemainingToday">Requests this member can still make today; 0 when the help is not available.</param>
public sealed record AiAvailability(bool Available, int RemainingToday, int RequestsPerDay);

public sealed record AiTextResult(AdText Text, int RemainingToday);

/// <summary>How many calls run at once in this process.</summary>
public sealed class AiConcurrency(AiOptions options) : IDisposable
{
    private readonly SemaphoreSlim _slots = new(options.MaxConcurrent);

    public bool TryEnter() => _slots.Wait(0);

    public void Leave() => _slots.Release();

    public void Dispose() => _slots.Dispose();
}

/// <summary>AI help with the text of a room ad (FR-AI-01, FR-AI-02, ADR-0027). Nothing here changes an ad.</summary>
public sealed class AiTextService(
    IAiTextProvider provider,
    IAiLimits limits,
    IAiTextScreen screen,
    IAiRequestRepository repository,
    IAiUnitOfWork unitOfWork,
    AiConcurrency concurrency,
    AiOptions options,
    TimeProvider clock)
{
    private const long MicrosPerUsd = 1_000_000;

    /// <summary>Room for the output format, which the provider adds to the prompt.</summary>
    private const int FormatTokens = 1000;

    public async Task<AiAvailability> AvailabilityAsync(Guid userId, CancellationToken cancellationToken)
    {
        var current = await limits.CurrentAsync(cancellationToken).ConfigureAwait(false);
        if (!provider.IsConfigured || !current.Enabled)
        {
            return new AiAvailability(false, 0, current.RequestsPerDay);
        }

        var (day, month) = Periods();
        return await unitOfWork.ExecuteAsync(async ct =>
        {
            var spent = (await repository.UsageAsync(month, ct).ConfigureAwait(false)).CostMicros;
            var used = await repository.CountAsync(userId, day, ct).ConfigureAwait(false);
            return spent + options.Price.CostMicros(FormatTokens, options.MaxOutputTokens) > current.MonthlyBudgetUsd * MicrosPerUsd
                ? new AiAvailability(false, 0, current.RequestsPerDay)
                : new AiAvailability(true, Math.Max(0, current.RequestsPerDay - used), current.RequestsPerDay);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>This month's requests and cost, reservations included.</summary>
    public Task<AiUsage> UsageThisMonthAsync(CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(ct => repository.UsageAsync(Periods().Month, ct), cancellationToken);

    /// <exception cref="AiDomainException"><c>ai.unavailable</c>, <c>ai.not_enough_answers</c>, <c>ai.text_missing</c>,
    /// <c>ai.contact_details</c>, <c>ai.busy</c>, <c>ai.daily_limit</c>, <c>ai.budget_used</c>, <c>ai.no_answer</c>, <c>ai.answer_unusable</c>.</exception>
    public async Task<AiTextResult> GenerateAsync(Guid userId, AdTextJob job, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);
        var current = await limits.CurrentAsync(cancellationToken).ConfigureAwait(false);
        if (!provider.IsConfigured || !current.Enabled)
        {
            throw new AiDomainException("ai.unavailable", "AI help is not available.");
        }

        var prompt = AdTextRules.Prompt(job, options.MaxOutputTokens);
        if (job.Task != AiTask.Write && screen.HasContactDetails(job.Text.TitleMy, job.Text.TitleEn, job.Text.DescriptionMy, job.Text.DescriptionEn))
        {
            throw new AiDomainException("ai.contact_details", "Remove phone numbers, links and unit numbers from the text first.");
        }

        if (!concurrency.TryEnter())
        {
            throw new AiDomainException("ai.busy", "Too many people are using AI help right now; try again in a minute.");
        }

        try
        {
            var (requestId, remaining) = await ReserveAsync(userId, job.Task, prompt, current, cancellationToken).ConfigureAwait(false);

            // From here the call may cost money: it runs to its end and is recorded even if the caller goes away.
            AiReply reply;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(options.TimeoutSeconds), clock);
            try
            {
                reply = await provider.GenerateAsync(prompt, timeout.Token).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                await FinishAsync(requestId, r => r.NotAnswered(ex is not AiProviderException { MayBeCharged: false }, clock.GetUtcNow())).ConfigureAwait(false);
                if (ex is AiProviderException or OperationCanceledException)
                {
                    throw new AiDomainException("ai.no_answer", "The AI did not answer; try again later.");
                }

                throw;
            }

            var text = reply.Fields is null ? null : AdTextRules.Check(job, prompt, reply.Fields, screen);
            await FinishAsync(requestId, r => r.Answered(text is not null, reply.InputTokens, reply.OutputTokens,
                options.Price.CostMicros(reply.InputTokens, reply.OutputTokens), clock.GetUtcNow())).ConfigureAwait(false);
            return text is null
                ? throw new AiDomainException("ai.answer_unusable", "The AI's text did not match your answers, so it is not shown.")
                : new AiTextResult(text, remaining);
        }
        finally
        {
            concurrency.Leave();
        }
    }

    /// <summary>Counts and reserves in one step under a lock, so parallel requests cannot pass a limit together.</summary>
    private Task<(Guid Id, int Remaining)> ReserveAsync(Guid userId, AiTask task, AiPrompt prompt, AiLimits current, CancellationToken cancellationToken)
    {
        // A token is at least one byte of text, so the bytes are an upper bound for the input.
        var reserve = options.Price.CostMicros(Encoding.UTF8.GetByteCount(prompt.System) + Encoding.UTF8.GetByteCount(prompt.User) + FormatTokens, prompt.MaxOutputTokens);
        var (day, month) = Periods();
        return unitOfWork.ExecuteAsync(async ct =>
        {
            await repository.LockAsync(ct).ConfigureAwait(false);
            var used = await repository.CountAsync(userId, day, ct).ConfigureAwait(false);
            if (used >= current.RequestsPerDay)
            {
                throw new AiDomainException("ai.daily_limit", $"You can use AI help {current.RequestsPerDay} times a day.");
            }

            if ((await repository.UsageAsync(month, ct).ConfigureAwait(false)).CostMicros + reserve > current.MonthlyBudgetUsd * MicrosPerUsd)
            {
                throw new AiDomainException("ai.budget_used", "AI help is used up for this month.");
            }

            var request = AiRequest.Start(userId, task, options.Model, reserve, clock.GetUtcNow());
            repository.Add(request);
            return (request.Id, current.RequestsPerDay - used - 1);
        }, cancellationToken);
    }

    private Task<bool> FinishAsync(Guid id, Action<AiRequest> finish) =>
        unitOfWork.ExecuteAsync(async ct =>
        {
            if (await repository.FindAsync(id, ct).ConfigureAwait(false) is { } request)
            {
                finish(request);
            }

            return true;
        }, CancellationToken.None);

    private (DateTimeOffset Day, DateTimeOffset Month) Periods()
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(options.TimeZone);
        var today = TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).Date;
        return (Start(today), Start(new DateTime(today.Year, today.Month, 1)));

        DateTimeOffset Start(DateTime local) => new(TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), zone));
    }
}
