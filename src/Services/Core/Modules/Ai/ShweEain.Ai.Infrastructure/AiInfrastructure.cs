using Microsoft.EntityFrameworkCore;
using ShweEain.Ai.Application;
using ShweEain.Ai.Domain;
using ShweEain.Ai.Infrastructure.Persistence;
using ShweEain.BuildingBlocks.Infrastructure.Persistence;

namespace ShweEain.Ai.Infrastructure;

internal sealed class AiRequestRepository(AiDbContext db) : IAiRequestRepository
{
    private const int BudgetLockClass = 1801;

    public Task LockAsync(CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({BudgetLockClass}, 0)", cancellationToken);

    public Task<int> CountAsync(Guid userId, DateTimeOffset since, CancellationToken cancellationToken) =>
        db.Requests.CountAsync(r => r.UserId == userId && r.StartedAt >= since && r.Status != AiRequestStatus.Failed, cancellationToken);

    public async Task<AiUsage> UsageAsync(DateTimeOffset since, CancellationToken cancellationToken)
    {
        var usage = await db.Requests.Where(r => r.StartedAt >= since && r.Status != AiRequestStatus.Failed)
            .GroupBy(_ => 1).Select(g => new { Count = g.Count(), Cost = g.Sum(r => r.CostMicros) })
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return new AiUsage(usage?.Count ?? 0, usage?.Cost ?? 0);
    }

    public Task<AiRequest?> FindAsync(Guid id, CancellationToken cancellationToken) => db.Requests.SingleOrDefaultAsync(r => r.Id == id, cancellationToken);

    public void Add(AiRequest request) => db.Requests.Add(request);

    public Task ForgetAsync(Guid userId, CancellationToken cancellationToken) =>
        db.Requests.Where(r => r.UserId == userId).ExecuteUpdateAsync(u => u.SetProperty(r => r.UserId, (Guid?)null), cancellationToken);

    public Task<int> EraseBeforeAsync(DateTimeOffset before, CancellationToken cancellationToken) =>
        db.Requests.Where(r => r.StartedAt < before).ExecuteDeleteAsync(cancellationToken);
}

internal sealed class AiUnitOfWork(AiDbContext db) : IAiUnitOfWork
{
    public Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        return db.Database.CreateExecutionStrategy().ExecuteAsync(
            work,
            static async (context, work, ct) =>
            {
                context.ChangeTracker.Clear();
                await using var transaction = await context.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
                var result = await work(ct).ConfigureAwait(false);
                await context.SaveChangesAsync(ct).ConfigureAwait(false);
                await transaction.CommitAsync(ct).ConfigureAwait(false);
                return result;
            },
            verifySucceeded: null,
            cancellationToken);
    }
}

internal sealed class AiPersonalData(AiDbContext db) : IPersonalDataSource
{
    public async Task<IReadOnlyList<PersonalDataSection>> ReadAsync(PersonalDataRequest request, CancellationToken cancellationToken) =>
    [
        await db.ReadPersonalDataAsync("aiRequests", $"""
            SELECT COALESCE(jsonb_agg(jsonb_build_object('task', task, 'model', model, 'status', status, 'startedAt', started_at) ORDER BY started_at), '[]')::text AS "Value"
            FROM ai.request WHERE user_id = {request.UserId}
            """, cancellationToken).ConfigureAwait(false),
    ];
}
