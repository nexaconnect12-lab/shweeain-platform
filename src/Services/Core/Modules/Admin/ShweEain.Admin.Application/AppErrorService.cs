using System.ComponentModel.DataAnnotations;
using ShweEain.Admin.Domain;

namespace ShweEain.Admin.Application;

/// <summary>Error reports of the app (configuration section <c>AppErrors</c>).</summary>
public sealed class AppErrorOptions
{
    public const string SectionName = "AppErrors";

    /// <summary>For one visitor (address).</summary>
    [Range(1, 60)] public int PerVisitorPerMinute { get; set; } = 10;

    [Range(1, 1000)] public int PerVisitorPerDay { get; set; } = 50;

    /// <summary>New errors from everybody in 24 hours: bounds what a flood from many addresses can store.</summary>
    [Range(1, 10_000)] public int NewPerDay { get; set; } = 200;

    /// <summary>How many the staff portal shows, the last seen first.</summary>
    [Range(5, 200)] public int Shown { get; set; } = 50;
}

public interface IAppErrorRepository
{
    /// <summary>Counts it when it is known; false when it is not.</summary>
    Task<bool> SeeAgainAsync(AppError seen, CancellationToken cancellationToken);

    /// <summary>Stores it, or counts it when another request was faster.</summary>
    Task AddAsync(AppError seen, CancellationToken cancellationToken);

    Task<int> CountNewSinceAsync(DateTimeOffset since, CancellationToken cancellationToken);

    Task<IReadOnlyList<AppError>> ListAsync(int limit, CancellationToken cancellationToken);
}

/// <summary>Errors inside the app: the app reports them without saying who uses it, staff read them.</summary>
public sealed class AppErrorService(IAppErrorRepository errors, IAdminUnitOfWork unitOfWork, AppErrorOptions options, TimeProvider clock)
{
    /// <exception cref="AdminDomainException"><c>app_error.invalid</c>.</exception>
    public Task ReportAsync(AppPlatform platform, int build, string? kind, string? page, string? trace, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var seen = AppError.See(Guid.CreateVersion7(now), platform, build, kind, page, trace, now);
        return unitOfWork.ExecuteAsync(async ct =>
        {
            // Over the limit a new one is dropped without a word: the app could do nothing about it.
            if (!await errors.SeeAgainAsync(seen, ct).ConfigureAwait(false)
                && await errors.CountNewSinceAsync(now.AddHours(-24), ct).ConfigureAwait(false) < options.NewPerDay)
            {
                await errors.AddAsync(seen, ct).ConfigureAwait(false);
            }

            return true;
        }, cancellationToken);
    }

    public Task<IReadOnlyList<AppError>> ListAsync(CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(ct => errors.ListAsync(options.Shown, ct), cancellationToken);
}
