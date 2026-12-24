using Microsoft.EntityFrameworkCore;

namespace ShweEain.BuildingBlocks.Infrastructure.Persistence;

/// <summary>One named part of a person's data export, as JSON text.</summary>
public sealed record PersonalDataSection(string Name, string Json);

/// <summary>
/// Whose data, and since when ended ads are past their period: such an ad, like a deleted one, is only still stored
/// because of a report, so exporting it would tell the person that they were reported (ADR-0020).
/// </summary>
public sealed record PersonalDataRequest(Guid UserId, DateTimeOffset EndedAdsSince);

/// <summary>
/// What a module holds about one person, for the export they can download (ADR-0020). Each module lists its columns
/// explicitly: nothing about other people, no secrets and no moderation data, and new columns are not exported until
/// someone decides so.
/// </summary>
public interface IPersonalDataSource
{
    Task<IReadOnlyList<PersonalDataSection>> ReadAsync(PersonalDataRequest request, CancellationToken cancellationToken);
}

/// <summary>Data that can be too large to hold in memory: written to its own file, a page at a time.</summary>
public interface IPersonalDataPages
{
    string FileName { get; }

    /// <summary>Pages, each a non-empty JSON array.</summary>
    IAsyncEnumerable<string> ReadAsync(Guid userId, CancellationToken cancellationToken);
}

public static class PersonalDataSql
{
    /// <summary>Runs a query that returns one JSON text column named <c>Value</c>; no row or null becomes <c>null</c>.</summary>
    public static async Task<PersonalDataSection> ReadPersonalDataAsync(this DbContext db, string name, FormattableString sql, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        var rows = await db.Database.SqlQuery<string?>(sql).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new PersonalDataSection(name, rows.Count == 0 ? "null" : rows[0] ?? "null");
    }
}
