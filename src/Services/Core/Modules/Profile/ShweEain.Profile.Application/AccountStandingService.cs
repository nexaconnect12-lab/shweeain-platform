using ShweEain.Profile.Domain;

namespace ShweEain.Profile.Application;

/// <summary>
/// Account standing for administrators (Phase 20, ADR-0018): the suspension flag other modules check through their
/// member ports, and a read-only summary for the admin portal. The Admin module decides and audits; this only applies.
/// </summary>
public sealed class AccountStandingService(
    IProfileRepository repository,
    IAdvertiserRepository advertisers,
    IProfileUnitOfWork unitOfWork,
    ProfileOptions options,
    TimeProvider clock)
{
    /// <summary>
    /// Sets or lifts the suspension flag, creating the profile if the account never used the app (staff accounts).
    /// A deleted account has nothing left to flag: nothing happens.
    /// </summary>
    public async Task SetSuspendedAsync(Guid userId, bool suspended, CancellationToken cancellationToken)
    {
        if (await repository.IsDeletedAsync(userId, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        await ProfileScope.RunAsync(repository, unitOfWork, options, clock, userId, lockForUpdate: true, (profile, now, _) =>
        {
            if (suspended)
            {
                profile.Suspend(now);
            }
            else
            {
                profile.Unsuspend(now);
            }

            return Task.FromResult(true);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The summary of an account; never creates a profile.</summary>
    public async Task<AccountSummaryView> GetSummaryAsync(Guid userId, CancellationToken cancellationToken)
    {
        var profile = await repository.FindAsync(userId, lockForUpdate: false, cancellationToken).ConfigureAwait(false);
        if (profile is null)
        {
            var deleted = await repository.IsDeletedAsync(userId, cancellationToken).ConfigureAwait(false);
            return new AccountSummaryView(userId, false, deleted, null, null, null, null, null, null, false, 0);
        }

        var advertiser = await advertisers.FindAdvertiserAsync(userId, cancellationToken).ConfigureAwait(false);
        var blocks = await repository.ListBlocksAsync(userId, cancellationToken).ConfigureAwait(false);
        return new AccountSummaryView(
            userId,
            true,
            false,
            profile.DisplayName,
            profile.Language,
            profile.CreatedAt,
            profile.DeletionScheduledFor,
            profile.SuspendedAt,
            advertiser?.Kind,
            advertiser?.CeaNumber is not null,
            blocks.Count);
    }
}
