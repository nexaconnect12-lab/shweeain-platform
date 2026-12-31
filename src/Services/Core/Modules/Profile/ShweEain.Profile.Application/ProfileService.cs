using ShweEain.Profile.Domain;

namespace ShweEain.Profile.Application;

/// <summary>
/// Use cases of the signed-in user's own profile (FR-ACC-05, FR-ACC-06). Every method takes the caller's user ID from
/// the validated access token, never from the request, so one user can never reach another's profile.
/// </summary>
public sealed class ProfileService(
    IProfileRepository repository,
    IProfileUnitOfWork unitOfWork,
    IListingAdvertiserLookup listings,
    IEnumerable<IAccountClosureParticipant> participants,
    IAccountDeletionNotices notices,
    ProfileOptions options,
    TimeProvider clock)
{
    /// <summary>Returns the profile, creating it on first use.</summary>
    /// <exception cref="ProfileDomainException"><c>profile.account_deleted</c> when the account was deleted.</exception>
    public Task<ProfileView> GetAsync(Guid userId, CancellationToken cancellationToken) =>
        RunAsync(userId, lockForUpdate: false, (profile, _, _) => Task.FromResult(ProfileView.From(profile)), cancellationToken);

    public Task<ProfileView> UpdateAsync(Guid userId, ProfileUpdate update, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(update);
        return RunAsync(userId, lockForUpdate: true, (profile, now, _) =>
        {
            if (update.SetDisplayName)
            {
                profile.Rename(update.DisplayName, options.DisplayNameMaxLength, now);
            }

            var notifications = update.Notifications is { } patch
                ? new NotificationPreferences(
                    patch.SavedSearchAlerts ?? profile.Notifications.SavedSearchAlerts,
                    patch.Messages ?? profile.Notifications.Messages,
                    patch.ListingReminders ?? profile.Notifications.ListingReminders)
                : null;
            profile.ChangeSettings(update.Language, update.Appearance, notifications, now);
            if (update.MarketingConsent is { } consent)
            {
                profile.SetMarketingConsent(consent, now);
            }

            return Task.FromResult(ProfileView.From(profile));
        }, cancellationToken);
    }

    public Task<TermsView> GetTermsAsync(Guid userId, CancellationToken cancellationToken) =>
        RunAsync(userId, lockForUpdate: false, (profile, _, _) => Task.FromResult(Terms(profile)), cancellationToken);

    /// <exception cref="ProfileDomainException"><c>profile.terms_outdated</c> when <paramref name="version"/> is not the current one.</exception>
    public Task<TermsView> AcceptTermsAsync(Guid userId, int version, CancellationToken cancellationToken) =>
        RunAsync(userId, lockForUpdate: true, (profile, now, _) =>
        {
            profile.AcceptTerms(version, options.TermsVersion, now);
            return Task.FromResult(Terms(profile));
        }, cancellationToken);

    /// <summary>Whether the person accepted the current terms; never creates a profile.</summary>
    public async Task<bool> HasAcceptedTermsAsync(Guid userId, CancellationToken cancellationToken) =>
        options.TermsVersion == 0
        || (await repository.FindAsync(userId, lockForUpdate: false, cancellationToken).ConfigureAwait(false))?.TermsVersion == options.TermsVersion;

    private TermsView Terms(UserProfile profile) => new(options.TermsVersion, profile.TermsVersion, profile.TermsAcceptedAt);

    public Task<IReadOnlyList<BlockView>> ListBlocksAsync(Guid userId, CancellationToken cancellationToken) =>
        RunAsync(userId, lockForUpdate: false, async (_, _, ct) =>
        {
            var blocks = await repository.ListBlocksAsync(userId, ct).ConfigureAwait(false);
            return (IReadOnlyList<BlockView>)[.. blocks.OrderByDescending(b => b.CreatedAt).Select(b => new BlockView(b.Id, b.SourceListingId, b.CreatedAt))];
        }, cancellationToken);

    /// <summary>Blocks the advertiser of a listing. Blocking the same advertiser again returns the existing block.</summary>
    /// <exception cref="ProfileDomainException"><c>profile.listing_not_found</c>, <c>profile.block_self</c> or <c>profile.block_limit</c>.</exception>
    public async Task<BlockView> BlockAdvertiserAsync(Guid userId, Guid listingId, string? correlationId, CancellationToken cancellationToken)
    {
        var advertiser = await listings.FindAdvertiserAsync(listingId, cancellationToken).ConfigureAwait(false)
            ?? throw new ProfileDomainException("profile.listing_not_found", "The listing does not exist.");
        return await BlockUserAsync(userId, advertiser, listingId, correlationId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Blocks a person met in a conversation (Phase 17, ADR-0017), with the listing it was about when there is one.
    /// The caller has already checked that the two people are in a conversation; the blocked person's ID never comes
    /// from a request.
    /// </summary>
    public Task<BlockView> BlockUserAsync(Guid userId, Guid blockedUserId, Guid? sourceListingId, string? correlationId, CancellationToken cancellationToken) =>
        RunAsync(userId, lockForUpdate: true, async (profile, now, ct) =>
        {
            var blocks = await repository.ListBlocksAsync(userId, ct).ConfigureAwait(false);
            if (blocks.FirstOrDefault(b => b.BlockedUserId == blockedUserId) is { } existing)
            {
                return new BlockView(existing.Id, existing.SourceListingId, existing.CreatedAt);
            }

            if (blocks.Count >= options.MaxBlocks)
            {
                throw new ProfileDomainException("profile.block_limit", $"You can block at most {options.MaxBlocks} advertisers; unblock some first.");
            }

            var block = UserBlock.Create(Guid.CreateVersion7(now), userId, blockedUserId, sourceListingId, now);
            repository.AddBlock(block);
            repository.AddOutbox(ProfileEvents.ForBlocks(userId, profile.NextBlocksVersion(), [.. blocks, block], now, correlationId));
            return new BlockView(block.Id, block.SourceListingId, block.CreatedAt);
        }, cancellationToken);

    /// <summary>Returns false when the user has no such block.</summary>
    public Task<bool> UnblockAsync(Guid userId, Guid blockId, string? correlationId, CancellationToken cancellationToken) =>
        RunAsync(userId, lockForUpdate: true, async (profile, now, ct) =>
        {
            var blocks = await repository.ListBlocksAsync(userId, ct).ConfigureAwait(false);
            if (blocks.FirstOrDefault(b => b.Id == blockId) is not { } block)
            {
                return false;
            }

            repository.RemoveBlock(block);
            repository.AddOutbox(ProfileEvents.ForBlocks(userId, profile.NextBlocksVersion(), blocks.Where(b => b.Id != blockId), now, correlationId));
            return true;
        }, cancellationToken);

    /// <summary>
    /// Schedules deletion after <see cref="ProfileOptions.DeletionGraceDays"/> and hides the user's public listings.
    /// The schedule is committed first; if hiding fails, the view says <c>ListingsHidden = false</c> and the deletion
    /// worker retries the hiding (so does repeating the request, which never moves the schedule).
    /// </summary>
    public async Task<ProfileView> RequestDeletionAsync(Guid userId, CancellationToken cancellationToken)
    {
        DeletionNotice? notice = null;
        var view = await RunAsync(userId, lockForUpdate: true, (profile, now, _) =>
        {
            notice = profile.DeletionPending ? null : new DeletionNotice(userId, profile.Language, profile.IsSuspended);
            profile.RequestDeletion(now, TimeSpan.FromDays(options.DeletionGraceDays));
            return Task.FromResult(ProfileView.From(profile));
        }, cancellationToken).ConfigureAwait(false);
        if (notice is not null && view.Deletion is { } deletion)
        {
            var latest = deletion.RequestedAt.AddDays(Math.Max(options.DeletionGraceDays, options.DeletionHoldMaxDays));
            notices.Requested(notice, deletion.ScheduledFor, latest);
        }

        return await AccountClosure.HideListingsAsync(userId, repository, unitOfWork, participants, clock, cancellationToken).ConfigureAwait(false)
            ?? view;
    }

    /// <exception cref="ProfileDomainException"><c>profile.no_deletion_pending</c> or <c>profile.deletion_in_progress</c>.</exception>
    public Task<ProfileView> CancelDeletionAsync(Guid userId, CancellationToken cancellationToken) =>
        RunAsync(userId, lockForUpdate: true, (profile, now, _) =>
        {
            profile.CancelDeletion(now);
            return Task.FromResult(ProfileView.From(profile));
        }, cancellationToken);

    private Task<T> RunAsync<T>(Guid userId, bool lockForUpdate, Func<UserProfile, DateTimeOffset, CancellationToken, Task<T>> work, CancellationToken cancellationToken) =>
        ProfileScope.RunAsync(repository, unitOfWork, options, clock, userId, lockForUpdate, work, cancellationToken);
}

/// <summary>The transaction around every command on the caller's own profile, shared by the profile and advertiser use cases.</summary>
internal static class ProfileScope
{
    /// <summary>
    /// Loads (creating on first use) the caller's profile in a transaction and runs <paramref name="work"/>. A deleted
    /// account gets <c>profile.account_deleted</c>; a concurrent first use is retried once.
    /// </summary>
    public static async Task<T> RunAsync<T>(
        IProfileRepository repository,
        IProfileUnitOfWork unitOfWork,
        ProfileOptions options,
        TimeProvider clock,
        Guid userId,
        bool lockForUpdate,
        Func<UserProfile, DateTimeOffset, CancellationToken, Task<T>> work,
        CancellationToken cancellationToken)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("A user ID is required.", nameof(userId));
        }

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await unitOfWork.ExecuteAsync(async ct =>
                {
                    var now = clock.GetUtcNow();
                    var profile = await repository.FindAsync(userId, lockForUpdate, ct).ConfigureAwait(false);
                    if (profile is null)
                    {
                        if (await repository.IsDeletedAsync(userId, ct).ConfigureAwait(false))
                        {
                            throw new ProfileDomainException("profile.account_deleted", "This account has been deleted.");
                        }

                        profile = UserProfile.Create(userId, options.Default, now);
                        repository.Add(profile);
                    }

                    return await work(profile, now, ct).ConfigureAwait(false);
                }, cancellationToken).ConfigureAwait(false);
            }
            catch (ProfileConflictException) when (attempt < 2)
            {
                // Another request created or changed the profile at the same moment: run again on the stored state.
            }
        }
    }
}

/// <summary>Hiding the listings of a pending deletion, shared by the request and the worker's retry.</summary>
internal static class AccountClosure
{
    /// <summary>Returns the updated view, or null when hiding failed (the profile keeps <c>DeletionListingsHiddenAt</c> null).</summary>
    public static async Task<ProfileView?> HideListingsAsync(
        Guid userId, IProfileRepository repository, IProfileUnitOfWork unitOfWork, IEnumerable<IAccountClosureParticipant> participants, TimeProvider clock, CancellationToken cancellationToken)
    {
        try
        {
            foreach (var participant in participants)
            {
                await participant.OnDeletionRequestedAsync(userId, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return null;
        }

        return await unitOfWork.ExecuteAsync(async ct =>
        {
            var profile = await repository.FindAsync(userId, lockForUpdate: true, ct).ConfigureAwait(false);
            if (profile is null)
            {
                return null;
            }

            profile.MarkListingsHidden(clock.GetUtcNow());
            return ProfileView.From(profile);
        }, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>
/// Completes account deletions whose grace period is over (run by the deletion worker). Steps per account, each safe
/// to repeat: mark started → end the user's sessions → participants close the account's data → delete the Keycloak
/// user → participants once more (anything created meanwhile) → in one transaction delete blocks, advertiser data and profile, keep a
/// <see cref="DeletedAccount"/> record and publish <c>profile.account_deleted</c> → tell the person. A failed run postpones the account
/// with exponential backoff so it does not hold up others.
/// </summary>
public sealed class AccountDeletionService(
    IProfileRepository repository,
    IAdvertiserRepository advertisers,
    IProfileUnitOfWork unitOfWork,
    IIdentityProviderAdmin identity,
    IEnumerable<IAccountClosureParticipant> participants,
    IAccountDeletionHold hold,
    IAccountDeletionNotices notices,
    ProfileOptions options,
    TimeProvider clock)
{
    /// <summary>Longest wait between two tries of a failing account.</summary>
    public static readonly TimeSpan MaxRetryDelay = TimeSpan.FromHours(24);

    /// <summary>
    /// Retries hiding listings of pending deletions where that failed, then deletes up to
    /// <see cref="ProfileOptions.DeletionBatchSize"/> due accounts; one failure does not stop the others.
    /// <paramref name="onFailure"/> gets the user, the error and the number of failed runs of that account so far.
    /// </summary>
    public async Task<DeletionRunResult> RunAsync(Action<Guid, Exception, int>? onFailure, CancellationToken cancellationToken)
    {
        foreach (var userId in await repository.PendingListingHideAsync(options.DeletionBatchSize, cancellationToken).ConfigureAwait(false))
        {
            await AccountClosure.HideListingsAsync(userId, repository, unitOfWork, participants, clock, cancellationToken).ConfigureAwait(false);
        }

        var due = await repository.DueForDeletionAsync(clock.GetUtcNow(), options.DeletionBatchSize, cancellationToken).ConfigureAwait(false);
        int deleted = 0, failed = 0;
        foreach (var userId in due)
        {
            try
            {
                if (await DeleteAsync(userId, cancellationToken).ConfigureAwait(false))
                {
                    deleted++;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                failed++;
                var attempts = await RecordFailureAsync(userId, cancellationToken).ConfigureAwait(false);
                onFailure?.Invoke(userId, ex, attempts);
            }
        }

        return new DeletionRunResult(deleted, failed);
    }

    /// <summary>Delay after the n-th failure: the check interval doubled each time, at most <see cref="MaxRetryDelay"/>.</summary>
    public static TimeSpan RetryDelay(int attempts, int checkSeconds)
    {
        var seconds = checkSeconds * Math.Pow(2, Math.Min(Math.Max(attempts, 1) - 1, 20));
        return TimeSpan.FromSeconds(Math.Min(seconds, MaxRetryDelay.TotalSeconds));
    }

    private Task<int> RecordFailureAsync(Guid userId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
        {
            var profile = await repository.FindAsync(userId, lockForUpdate: true, ct).ConfigureAwait(false);
            if (profile is null)
            {
                return 0;
            }

            var now = clock.GetUtcNow();
            profile.RecordDeletionFailure(now, RetryDelay(profile.DeletionAttempts + 1, options.DeletionCheckSeconds));
            return profile.DeletionAttempts;
        }, cancellationToken);

    /// <summary>Returns false when the account is not (or no longer) due, for example cancelled meanwhile.</summary>
    public async Task<bool> DeleteAsync(Guid userId, CancellationToken cancellationToken)
    {
        var held = await hold.IsHeldAsync(userId, cancellationToken).ConfigureAwait(false);
        DeletionNotice? notice = null;
        var started = await unitOfWork.ExecuteAsync(async ct =>
        {
            var profile = await repository.FindAsync(userId, lockForUpdate: true, ct).ConfigureAwait(false);
            if (profile is null || !profile.IsDeletionDue(clock.GetUtcNow()))
            {
                return false;
            }

            if (held && profile.HoldDeletion(clock.GetUtcNow(), TimeSpan.FromMinutes(options.DeletionHoldRecheckMinutes), TimeSpan.FromDays(options.DeletionHoldMaxDays)))
            {
                return false;
            }

            profile.BeginDeletion(clock.GetUtcNow());
            notice = new DeletionNotice(userId, profile.Language, profile.IsSuspended);
            return true;
        }, cancellationToken).ConfigureAwait(false);
        if (!started)
        {
            return false;
        }

        var address = await notices.AddressAsync(userId, cancellationToken).ConfigureAwait(false);

        // Signing out first stops new work from the user's sessions (refresh tokens); access tokens live minutes.
        await identity.SignOutEverywhereAsync(userId, cancellationToken).ConfigureAwait(false);
        await CloseAsync(userId, cancellationToken).ConfigureAwait(false);
        await identity.DeleteUserAsync(userId, cancellationToken).ConfigureAwait(false);

        // Anything created with a still-valid access token between the first closing and the identity delete.
        await CloseAsync(userId, cancellationToken).ConfigureAwait(false);

        var deleted = await unitOfWork.ExecuteAsync(async ct =>
        {
            var profile = await repository.FindAsync(userId, lockForUpdate: true, ct).ConfigureAwait(false);
            if (profile is null)
            {
                return false;
            }

            var now = clock.GetUtcNow();
            foreach (var block in await repository.ListBlocksAsync(userId, ct).ConfigureAwait(false))
            {
                repository.RemoveBlock(block);
            }

            await repository.RemoveBlocksNamingAsync(userId, ct).ConfigureAwait(false);
            await advertisers.RemoveAdvertiserDataAsync(userId, ct).ConfigureAwait(false);
            repository.Remove(profile);
            repository.AddDeleted(new DeletedAccount(userId, profile.DeletionRequestedAt ?? now, now));
            repository.AddOutbox(ProfileEvents.ForDeletion(userId, profile.BlocksVersion + 1, now, correlationId: null));
            return true;
        }, cancellationToken).ConfigureAwait(false);
        if (deleted && notice is not null && address is not null)
        {
            notices.Finished(notice, address);
        }

        return deleted;
    }

    private async Task CloseAsync(Guid userId, CancellationToken cancellationToken)
    {
        foreach (var participant in participants)
        {
            await participant.OnAccountDeletingAsync(userId, cancellationToken).ConfigureAwait(false);
        }
    }
}

/// <summary>
/// Writes every profile's current block list as a new <c>profile.blocks_changed</c> snapshot and, for advertisers, a
/// <c>profile.advertiser_changed</c> snapshot (each with a new version), so a recreated or restored search database
/// gets its block and advertiser replicas back (<c>Core.Tools publish-profile-blocks</c>).
/// </summary>
public sealed class ProfileBlockRepublisher(IProfileRepository repository, IAdvertiserRepository advertisers, IProfileUnitOfWork unitOfWork, TimeProvider clock)
{
    public async Task<int> RepublishAllAsync(int batchSize, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(batchSize, 1);
        var written = 0;
        var after = Guid.Empty;
        while (true)
        {
            var page = await repository.ListUserIdsAsync(after, batchSize, cancellationToken).ConfigureAwait(false);
            if (page.Count == 0)
            {
                return written;
            }

            foreach (var userId in page)
            {
                var done = await unitOfWork.ExecuteAsync(async ct =>
                {
                    var profile = await repository.FindAsync(userId, lockForUpdate: true, ct).ConfigureAwait(false);
                    if (profile is null)
                    {
                        return false;
                    }

                    var now = clock.GetUtcNow();
                    var blocks = await repository.ListBlocksAsync(userId, ct).ConfigureAwait(false);
                    repository.AddOutbox(ProfileEvents.ForBlocks(userId, profile.NextBlocksVersion(), blocks, now, correlationId: null));
                    if (await advertisers.FindAdvertiserAsync(userId, ct).ConfigureAwait(false) is { } advertiser)
                    {
                        var contacts = await advertisers.ListContactsAsync(userId, ct).ConfigureAwait(false);
                        repository.AddOutbox(ProfileEvents.ForAdvertiser(
                            userId, profile.NextBlocksVersion(), advertiser.Kind, AdvertiserService.VisibleContacts(contacts), now, correlationId: null));
                    }

                    return true;
                }, cancellationToken).ConfigureAwait(false);
                written += done ? 1 : 0;
            }

            after = page[^1];
        }
    }
}
