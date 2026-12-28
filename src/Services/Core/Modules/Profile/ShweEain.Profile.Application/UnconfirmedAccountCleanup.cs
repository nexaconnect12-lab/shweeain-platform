namespace ShweEain.Profile.Application;

/// <summary>Registrations at the identity provider (Keycloak) whose e-mail address nobody confirmed.</summary>
public interface IUnconfirmedAccounts
{
    /// <summary>Accounts registered before the time that look unconfirmed. Members only: no staff, suspended or technical accounts.</summary>
    Task<IReadOnlyList<Guid>> ListAsync(DateTimeOffset registeredBefore, CancellationToken cancellationToken);

    /// <summary>Reads the account once more and deletes it only if it is still unconfirmed, enabled and not staff. False when it was kept.</summary>
    Task<bool> DeleteAsync(Guid userId, DateTimeOffset registeredBefore, CancellationToken cancellationToken);
}

/// <summary>
/// Deletes registrations nobody confirmed within <see cref="ProfileOptions.UnconfirmedAccountDays"/> (K-206): the address may
/// belong to somebody else, and there is no reason to keep it. An account with a profile here has been used, so it stays
/// whatever the identity provider says about its address. No event is needed: nothing else knows the account.
/// </summary>
public sealed class UnconfirmedAccountCleanup(IUnconfirmedAccounts accounts, IProfileRepository repository, ProfileOptions options, TimeProvider clock)
{
    /// <summary>One failing account does not stop the others; the next run tries it again.</summary>
    public async Task<DeletionRunResult> RunAsync(Action<Guid, Exception>? onFailure, CancellationToken cancellationToken)
    {
        if (options.UnconfirmedAccountDays == 0)
        {
            return new DeletionRunResult(0, 0);
        }

        var before = clock.GetUtcNow().AddDays(-options.UnconfirmedAccountDays);
        var (deleted, failed) = (0, 0);
        foreach (var userId in await accounts.ListAsync(before, cancellationToken).ConfigureAwait(false))
        {
            try
            {
                if (await repository.FindAsync(userId, lockForUpdate: false, cancellationToken).ConfigureAwait(false) is null
                    && await accounts.DeleteAsync(userId, before, cancellationToken).ConfigureAwait(false))
                {
                    deleted++;
                }
            }
#pragma warning disable CA1031 // Reported to the caller.
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
            {
                failed++;
                onFailure?.Invoke(userId, ex);
            }
        }

        return new DeletionRunResult(deleted, failed);
    }
}
