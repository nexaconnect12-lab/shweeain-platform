using ShweEain.Profile.Application;
using ShweEain.Profile.Domain;

namespace ShweEain.Profile.Tests;

public sealed class UnconfirmedAccountTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
    private readonly ProfileServiceTests.FakeStore _store = new();
    private readonly FakeAccounts _accounts = new();

    [Fact]
    public async Task Deletes_registrations_older_than_the_days_of_the_setting()
    {
        var user = Guid.NewGuid();
        _accounts.Listed.Add(user);

        var result = await Cleanup(7).RunAsync(null, CancellationToken.None);

        Assert.Equal(new DeletionRunResult(1, 0), result);
        Assert.Equal([user], _accounts.Deleted);
        Assert.Equal(Now.AddDays(-7), _accounts.Before);
    }

    [Fact]
    public async Task An_account_that_was_used_here_stays()
    {
        var user = Guid.NewGuid();
        _store.Profiles.Add(UserProfile.Create(user, Language.My, Now.AddDays(-20)));
        _accounts.Listed.Add(user);

        Assert.Equal(new DeletionRunResult(0, 0), await Cleanup(7).RunAsync(null, CancellationToken.None));
        Assert.Empty(_accounts.Deleted);
    }

    [Fact]
    public async Task One_failure_does_not_stop_the_others()
    {
        var (broken, next) = (Guid.NewGuid(), Guid.NewGuid());
        _accounts.Listed.AddRange([broken, next]);
        _accounts.Broken = broken;
        var reported = new List<Guid>();

        Assert.Equal(new DeletionRunResult(1, 1), await Cleanup(7).RunAsync((id, _) => reported.Add(id), CancellationToken.None));
        Assert.Equal([broken], reported);
        Assert.Equal([next], _accounts.Deleted);
    }

    [Fact]
    public async Task Zero_days_switches_it_off()
    {
        _accounts.Listed.Add(Guid.NewGuid());

        Assert.Equal(new DeletionRunResult(0, 0), await Cleanup(0).RunAsync(null, CancellationToken.None));
        Assert.Null(_accounts.Before);
    }

    private UnconfirmedAccountCleanup Cleanup(int days) => new(_accounts, _store, new ProfileOptions { UnconfirmedAccountDays = days }, new FixedClock());

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakeAccounts : IUnconfirmedAccounts
    {
        public List<Guid> Listed { get; } = [];

        public List<Guid> Deleted { get; } = [];

        public Guid? Broken { get; set; }

        public DateTimeOffset? Before { get; private set; }

        public Task<IReadOnlyList<Guid>> ListAsync(DateTimeOffset registeredBefore, CancellationToken cancellationToken)
        {
            Before = registeredBefore;
            return Task.FromResult<IReadOnlyList<Guid>>(Listed);
        }

        public Task<bool> DeleteAsync(Guid userId, DateTimeOffset registeredBefore, CancellationToken cancellationToken)
        {
            if (userId == Broken)
            {
                throw new InvalidOperationException("Keycloak down");
            }

            Deleted.Add(userId);
            return Task.FromResult(true);
        }
    }
}
