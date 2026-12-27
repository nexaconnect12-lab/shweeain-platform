using System.Buffers.Text;
using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using ShweEain.Profile.Domain;

namespace ShweEain.Profile.Application;

/// <summary>Links for suspended people to their own data (configuration section <c>DataLink</c>).</summary>
public sealed class DataLinkOptions
{
    public const string SectionName = "DataLink";

    /// <summary>The public website, for example <c>https://toheain.com</c>. Empty: no links are sent.</summary>
    public string WebBaseUrl { get; set; } = string.Empty;

    [Range(1, 720)] public int ValidHours { get; set; } = 72;

    [Range(1, 20)] public int MaxDownloads { get; set; } = 5;

    /// <summary>Between two links for one account, so nobody's mailbox is flooded.</summary>
    [Range(0, 1440)] public int ResendMinutes { get; set; } = 10;
}

public interface IDataLinkRepository
{
    Task<DataLink?> FindLinkAsync(Guid userId, CancellationToken cancellationToken);

    Task<DataLink?> FindLinkAsync(byte[] tokenHash, bool lockForUpdate, CancellationToken cancellationToken);

    /// <summary>Deletes the account's link and everybody's expired ones.</summary>
    Task RemoveLinksAsync(Guid userId, DateTimeOffset expiredBefore, CancellationToken cancellationToken);

    void AddLink(DataLink link);
}

/// <summary>The secret goes into the e-mail and nowhere else.</summary>
public sealed record NewDataLink(string Token, Language Language, DateTimeOffset ExpiresAt);

/// <summary>What the holder of a valid link sees.</summary>
public sealed record DataLinkView(Guid UserId, DateTimeOffset ExpiresAt, DateTimeOffset? DeletionScheduledFor);

/// <summary>
/// Makes and checks the links. A link works only while the account is suspended: everybody else signs in. It proves
/// that the person can read the mailbox of the account, which is what a password reset asks for too.
/// </summary>
public sealed class DataLinkService(IProfileRepository profiles, IDataLinkRepository links, IProfileUnitOfWork unitOfWork, DataLinkOptions options, TimeProvider clock)
{
    private const int TokenBytes = 32;

    /// <summary>A new link; an earlier one of the account stops working.</summary>
    /// <exception cref="ProfileDomainException"><c>data_link.not_suspended</c>, <c>data_link.sent_recently</c> or <c>profile.account_deleted</c>.</exception>
    public Task<NewDataLink> CreateAsync(Guid userId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
        {
            var now = clock.GetUtcNow();
            if (await profiles.FindAsync(userId, lockForUpdate: true, ct).ConfigureAwait(false) is not { } profile)
            {
                throw new ProfileDomainException("profile.account_deleted", "No such account, or it was deleted.");
            }

            if (!profile.IsSuspended)
            {
                throw new ProfileDomainException("data_link.not_suspended", "Only a suspended account needs a link; everybody else signs in.");
            }

            if (await links.FindLinkAsync(userId, ct).ConfigureAwait(false) is { } last && now < last.CreatedAt.AddMinutes(options.ResendMinutes))
            {
                throw new ProfileDomainException("data_link.sent_recently", "A link was sent a few minutes ago.");
            }

            await links.RemoveLinksAsync(userId, now, ct).ConfigureAwait(false);
            var token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenBytes));
            var link = DataLink.Create(userId, Hash(token), now, TimeSpan.FromHours(options.ValidHours));
            links.AddLink(link);
            return new NewDataLink(token, profile.Language, link.ExpiresAt);
        }, cancellationToken);

    /// <summary>Takes back a link that could not be sent.</summary>
    public Task<bool> RemoveAsync(Guid userId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
        {
            await links.RemoveLinksAsync(userId, clock.GetUtcNow(), ct).ConfigureAwait(false);
            return true;
        }, cancellationToken);

    /// <exception cref="ProfileDomainException"><c>data_link.invalid</c>: unknown, expired or replaced, or the account is no longer suspended.</exception>
    public Task<DataLinkView> OpenAsync(string? token, CancellationToken cancellationToken) => UseAsync(token, countDownload: false, cancellationToken);

    /// <exception cref="ProfileDomainException"><c>data_link.invalid</c> or <c>data_link.download_limit</c>.</exception>
    public Task<DataLinkView> OpenForDownloadAsync(string? token, CancellationToken cancellationToken) => UseAsync(token, countDownload: true, cancellationToken);

    private Task<DataLinkView> UseAsync(string? token, bool countDownload, CancellationToken cancellationToken)
    {
        if (token is null || token.Length != Base64Url.GetEncodedLength(TokenBytes))
        {
            throw Invalid();
        }

        return unitOfWork.ExecuteAsync(async ct =>
        {
            var link = await links.FindLinkAsync(Hash(token), countDownload, ct).ConfigureAwait(false);
            if (link is null || !link.IsValid(clock.GetUtcNow())
                || await profiles.FindAsync(link.UserId, lockForUpdate: false, ct).ConfigureAwait(false) is not { IsSuspended: true } profile)
            {
                throw Invalid();
            }

            if (countDownload)
            {
                link.CountDownload(options.MaxDownloads);
            }

            return new DataLinkView(link.UserId, link.ExpiresAt, profile.DeletionScheduledFor);
        }, cancellationToken);
    }

    /// <summary>The secret is 256 random bits, so a plain hash is enough: there is nothing to guess.</summary>
    private static byte[] Hash(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));

    private static ProfileDomainException Invalid() => new("data_link.invalid", "The link does not work (any more).");
}
