using System.ComponentModel.DataAnnotations;
using ShweEain.Admin.Domain;

namespace ShweEain.Admin.Application;

/// <summary>The website's feedback form (configuration section <c>Feedback</c>).</summary>
public sealed class FeedbackOptions
{
    public const string SectionName = "Feedback";

    /// <summary>For one visitor (address).</summary>
    [Range(1, 60)] public int PerVisitorPerMinute { get; set; } = 3;

    [Range(1, 1000)] public int PerVisitorPerDay { get; set; } = 10;

    /// <summary>All visitors together in 24 hours: bounds what a flood from many addresses can store.</summary>
    [Range(1, 10_000)] public int PerDay { get; set; } = 100;

    [Range(0, 1000)] public int ScreenshotsPerDay { get; set; } = 30;

    [Range(100 * 1024, 9 * 1024 * 1024)] public int MaxScreenshotBytes { get; set; } = 8 * 1024 * 1024;

    [Range(5, 200)] public int PageSize { get; set; } = 25;
}

public sealed record NewFeedback(FeedbackTopic Topic, string? Text, string? Email, string? Language);

public sealed record FeedbackPage(IReadOnlyList<Feedback> Items, string? NextCursor);

public interface IFeedbackRepository
{
    void Add(Feedback feedback);

    void Add(FeedbackScreenshot screenshot);

    /// <summary>With its screenshot.</summary>
    void Remove(Feedback feedback);

    Task<Feedback?> FindAsync(Guid id, bool lockForUpdate, CancellationToken cancellationToken);

    Task<byte[]?> FindScreenshotAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>New ones oldest first, done ones newest first.</summary>
    Task<IReadOnlyList<Feedback>> ListAsync(FeedbackStatus status, AppealCursor? after, int limit, CancellationToken cancellationToken);

    Task<(int All, int Screenshots)> CountSinceAsync(DateTimeOffset since, CancellationToken cancellationToken);

    Task<int> CountNewAsync(CancellationToken cancellationToken);
}

/// <summary>Feedback from the website: anybody writes, staff read and mark it as done.</summary>
public sealed class FeedbackService(IFeedbackRepository feedback, IAdminRepository repository, IAdminUnitOfWork unitOfWork, FeedbackOptions options, TimeProvider clock)
{
    private static readonly Guid Everybody = new("5feedbac-0000-4000-8000-000000000001");

    /// <param name="screenshot">Turns the upload into a clean JPEG; called only when there is room for one.</param>
    /// <exception cref="AdminDomainException"><c>feedback.*</c>.</exception>
    public async Task<Feedback> WriteAsync(NewFeedback written, Func<CancellationToken, Task<byte[]>>? screenshot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(written);
        // The text first, and the limits before the costly picture; both again when it is stored.
        _ = Create(written, false);
        await unitOfWork.ExecuteAsync(async ct =>
        {
            await EnsureRoomAsync(screenshot is not null, ct).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);
        var jpeg = screenshot is null ? null : await screenshot(cancellationToken).ConfigureAwait(false);
        return await unitOfWork.ExecuteAsync(async ct =>
        {
            await repository.LockAsync(Everybody, ct).ConfigureAwait(false);
            await EnsureRoomAsync(jpeg is not null, ct).ConfigureAwait(false);
            var stored = Create(written, jpeg is not null);
            feedback.Add(stored);
            if (jpeg is not null)
            {
                feedback.Add(new FeedbackScreenshot(stored.Id, jpeg));
            }

            return stored;
        }, cancellationToken).ConfigureAwait(false);
    }

    public Task<FeedbackPage> ListAsync(FeedbackStatus status, string? cursor, CancellationToken cancellationToken)
    {
        var after = cursor is null ? null : AppealService.ReadCursor(cursor) ?? throw new AdminDomainException("admin.invalid_cursor", "The page link is not valid.");
        return unitOfWork.ExecuteAsync(async ct =>
        {
            var items = await feedback.ListAsync(status, after, options.PageSize + 1, ct).ConfigureAwait(false);
            var more = items.Count > options.PageSize;
            var page = more ? [.. items.Take(options.PageSize)] : items;
            return new FeedbackPage(page, more ? AppealService.WriteCursor(page[^1].CreatedAt, page[^1].Id) : null);
        }, cancellationToken);
    }

    public Task<Feedback?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(ct => feedback.FindAsync(id, false, ct), cancellationToken);

    public Task<byte[]?> GetScreenshotAsync(Guid id, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(ct => feedback.FindScreenshotAsync(id, ct), cancellationToken);

    public Task<int> CountNewAsync(CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(feedback.CountNewAsync, cancellationToken);

    /// <summary>Null when it does not exist (any more). Marking it twice changes nothing.</summary>
    public Task<Feedback?> MarkDoneAsync(AdminActor actor, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return unitOfWork.ExecuteAsync(async ct =>
        {
            var found = await feedback.FindAsync(id, true, ct).ConfigureAwait(false);
            var now = clock.GetUtcNow();
            if (found is not null && found.MarkDone(actor.Id, now))
            {
                var record = new AuditRecord(actor.Id, actor.Roles, AuditActions.FeedbackDone, "feedback", id.ToString(), CorrelationId: actor.CorrelationId);
                await AuditLog.AppendAsync(repository, record, now, ct).ConfigureAwait(false);
            }

            return found;
        }, cancellationToken);
    }

    /// <summary>
    /// Deletes one entry for good, for somebody who asks for it before the retention time is over. The audit log keeps who
    /// did it and when, nothing of what was written. False when it does not exist (any more).
    /// </summary>
    public Task<bool> DeleteAsync(AdminActor actor, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return unitOfWork.ExecuteAsync(async ct =>
        {
            if (await feedback.FindAsync(id, true, ct).ConfigureAwait(false) is not { } found)
            {
                return false;
            }

            feedback.Remove(found);
            var record = new AuditRecord(actor.Id, actor.Roles, AuditActions.FeedbackDeleted, "feedback", id.ToString(), CorrelationId: actor.CorrelationId);
            await AuditLog.AppendAsync(repository, record, clock.GetUtcNow(), ct).ConfigureAwait(false);
            return true;
        }, cancellationToken);
    }

    private Feedback Create(NewFeedback w, bool hasScreenshot)
    {
        var now = clock.GetUtcNow();
        return Feedback.Write(Guid.CreateVersion7(now), w.Topic, w.Text, w.Email, w.Language, hasScreenshot, now);
    }

    private async Task EnsureRoomAsync(bool withScreenshot, CancellationToken cancellationToken)
    {
        var (all, screenshots) = await feedback.CountSinceAsync(clock.GetUtcNow().AddHours(-24), cancellationToken).ConfigureAwait(false);
        if (all >= options.PerDay)
        {
            throw new AdminDomainException("feedback.daily_limit", "Too much feedback today; try again tomorrow.");
        }

        if (withScreenshot && screenshots >= options.ScreenshotsPerDay)
        {
            throw new AdminDomainException("feedback.screenshot_limit", "No more screenshots today; send it without one.");
        }
    }
}
