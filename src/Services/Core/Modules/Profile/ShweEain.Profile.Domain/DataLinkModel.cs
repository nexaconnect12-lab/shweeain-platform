namespace ShweEain.Profile.Domain;

/// <summary>
/// A link sent to the e-mail address of a suspended account, whose owner cannot sign in, to download or delete the
/// account's data (K-203, ADR-0032). One per account. Only a hash of its secret is stored, so the database cannot open it.
/// </summary>
public sealed class DataLink
{
    private DataLink()
    {
    }

    public Guid UserId { get; private set; }

    public byte[] TokenHash { get; private set; } = [];

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public int Downloads { get; private set; }

    public static DataLink Create(Guid userId, byte[] tokenHash, DateTimeOffset now, TimeSpan lifetime) =>
        new() { UserId = userId, TokenHash = tokenHash, CreatedAt = now, ExpiresAt = now + lifetime };

    public bool IsValid(DateTimeOffset now) => now < ExpiresAt;

    /// <exception cref="ProfileDomainException"><c>data_link.download_limit</c>.</exception>
    public void CountDownload(int max)
    {
        if (Downloads >= max)
        {
            throw new ProfileDomainException("data_link.download_limit", "The data was already downloaded as often as this link allows.");
        }

        Downloads++;
    }
}
