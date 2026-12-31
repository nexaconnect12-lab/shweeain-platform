using Microsoft.EntityFrameworkCore;
using ShweEain.Messaging.Application;
using ShweEain.Messaging.Domain;
using ShweEain.Messaging.Infrastructure.Persistence;

namespace ShweEain.Messaging.Infrastructure;

internal sealed class MessagingRepository(MessagingDbContext db) : IMessagingRepository
{
    private const int UserLockClass = 1701;

    public Task<Conversation?> FindConversationAsync(Guid id, bool lockForUpdate, CancellationToken cancellationToken) =>
        lockForUpdate
            ? db.Conversations.FromSql($"SELECT * FROM messaging.conversation WHERE id = {id} FOR UPDATE").SingleOrDefaultAsync(cancellationToken)
            : db.Conversations.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, cancellationToken);

    public Task<Conversation?> FindBySubjectAsync(SubjectKind kind, Guid subjectId, Guid starterId, CancellationToken cancellationToken) =>
        db.Conversations.AsNoTracking().SingleOrDefaultAsync(c => c.SubjectKind == kind && c.SubjectId == subjectId && c.StarterId == starterId, cancellationToken);

    public async Task<IReadOnlyList<Conversation>> ListPinnedAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.Conversations.AsNoTracking()
            .Where(c => (c.StarterId == userId && c.StarterPinnedAt != null) || (c.OwnerId == userId && c.OwnerPinnedAt != null))
            .OrderByDescending(c => c.LastMessageAt).ThenByDescending(c => c.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<StarredRecord>> StarredAsync(Guid userId, DateTimeOffset? beforeAt, Guid? beforeId, int limit, CancellationToken cancellationToken)
    {
        // The plain "has a star" condition is what the partial index ix_message_starred covers.
        var query =
            from c in db.Conversations.AsNoTracking()
            join m in db.Messages.AsNoTracking() on c.Id equals m.ConversationId
            where (c.StarterId == userId || c.OwnerId == userId) && (m.SenderStarredAt != null || m.RecipientStarredAt != null)
            select new { c, m, At = m.SenderId == userId ? m.SenderStarredAt : m.RecipientStarredAt };
        query = query.Where(x => x.At != null);
        if (beforeAt is { } at && beforeId is { } id)
        {
            query = query.Where(x => EF.Functions.LessThan(ValueTuple.Create(x.At!.Value, x.m.Id), ValueTuple.Create(at, id)));
        }

        var found = await query.OrderByDescending(x => x.At).ThenByDescending(x => x.m.Id).Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. found.Select(x => new StarredRecord(x.c, x.m))];
    }

    public async Task<IReadOnlyList<Conversation>> ListConversationsAsync(Guid userId, DateTimeOffset? beforeAt, Guid? beforeId, int limit, CancellationToken cancellationToken)
    {
        var query = db.Conversations.AsNoTracking()
            .Where(c => (c.StarterId == userId && c.StarterHiddenAt == null && c.StarterPinnedAt == null) || (c.OwnerId == userId && c.OwnerHiddenAt == null && c.OwnerPinnedAt == null));
        if (beforeAt is { } at && beforeId is { } id)
        {
            query = query.Where(c => EF.Functions.LessThan(ValueTuple.Create(c.LastMessageAt, c.Id), ValueTuple.Create(at, id)));
        }

        return await query.OrderByDescending(c => c.LastMessageAt).ThenByDescending(c => c.Id).Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Conversation>> ListConversationsWithAsync(Guid userId, IReadOnlyCollection<Guid> otherIds, CancellationToken cancellationToken) =>
        otherIds.Count == 0
            ? []
            : await db.Conversations.AsNoTracking()
                .Where(c => (c.StarterId == userId && otherIds.Contains(c.OwnerId)) || (c.OwnerId == userId && otherIds.Contains(c.StarterId)))
                .OrderByDescending(c => c.LastMessageAt).ThenByDescending(c => c.Id)
                .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyDictionary<Guid, Message>> LastMessagesAsync(Guid viewerId, IReadOnlyCollection<Guid> conversationIds, CancellationToken cancellationToken)
    {
        if (conversationIds.Count == 0)
        {
            return new Dictionary<Guid, Message>();
        }

        var ids = conversationIds.ToArray();
        var last = await db.Messages.FromSql($"""
            SELECT m.* FROM messaging.conversation c
            CROSS JOIN LATERAL (
                SELECT * FROM messaging.message
                WHERE conversation_id = c.id AND NOT (CASE WHEN sender_id = {viewerId} THEN hidden_for_sender ELSE hidden_for_recipient END)
                ORDER BY seq DESC LIMIT 1) m
            WHERE c.id = ANY({ids})
            """).AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        return last.ToDictionary(m => m.ConversationId);
    }

    public async Task<IReadOnlyList<Message>> MessagesAsync(Guid viewerId, Guid conversationId, long? beforeSeq, int limit, CancellationToken cancellationToken)
    {
        var query = db.Messages.AsNoTracking().Where(m => m.ConversationId == conversationId && !(m.SenderId == viewerId ? m.HiddenForSender : m.HiddenForRecipient));
        if (beforeSeq is { } before)
        {
            query = query.Where(m => m.Seq < before);
        }

        return await query.OrderByDescending(m => m.Seq).Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyDictionary<long, Message>> MessagesAtAsync(Guid conversationId, IReadOnlyCollection<long> seqs, CancellationToken cancellationToken) =>
        seqs.Count == 0
            ? new Dictionary<long, Message>()
            : await db.Messages.AsNoTracking().Where(m => m.ConversationId == conversationId && seqs.Contains(m.Seq))
                .ToDictionaryAsync(m => m.Seq, cancellationToken).ConfigureAwait(false);

    public Task<Message?> FindMessageAsync(Guid conversationId, Guid messageId, bool forUpdate, CancellationToken cancellationToken) =>
        (forUpdate ? db.Messages : db.Messages.AsNoTracking()).SingleOrDefaultAsync(m => m.ConversationId == conversationId && m.Id == messageId, cancellationToken);

    public async Task<IReadOnlyList<Message>> LatestFromAsync(Guid conversationId, Guid senderId, int limit, CancellationToken cancellationToken) =>
        await db.Messages.AsNoTracking().Where(m => m.ConversationId == conversationId && m.SenderId == senderId)
            .OrderByDescending(m => m.Seq).Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<int> CountStartedSinceAsync(Guid starterId, DateTimeOffset since, CancellationToken cancellationToken) =>
        db.Conversations.CountAsync(c => c.StarterId == starterId && c.CreatedAt > since, cancellationToken);

    public async Task<long> UnreadTotalAsync(Guid userId, CancellationToken cancellationToken)
    {
        var asStarter = await db.Conversations.Where(c => c.StarterId == userId).SumAsync(c => (long?)(c.LastSeq - c.StarterReadSeq), cancellationToken).ConfigureAwait(false);
        var asOwner = await db.Conversations.Where(c => c.OwnerId == userId).SumAsync(c => (long?)(c.LastSeq - c.OwnerReadSeq), cancellationToken).ConfigureAwait(false);
        return (asStarter ?? 0) + (asOwner ?? 0);
    }

    public Task<ContactReveal?> FindRevealAsync(Guid userId, Guid listingId, CancellationToken cancellationToken) =>
        db.Reveals.SingleOrDefaultAsync(r => r.UserId == userId && r.ListingId == listingId, cancellationToken);

    public Task<int> CountRevealsSinceAsync(Guid userId, DateTimeOffset since, CancellationToken cancellationToken) =>
        db.Reveals.CountAsync(r => r.UserId == userId && r.RevealedAt > since, cancellationToken);

    public Task<bool> HasReportAsync(Guid reporterId, Guid conversationId, Guid? messageId, CancellationToken cancellationToken) =>
        db.Reports.AnyAsync(r => r.ReporterId == reporterId && r.ConversationId == conversationId && r.MessageId == messageId, cancellationToken);

    public Task<int> CountReportsSinceAsync(Guid reporterId, DateTimeOffset since, CancellationToken cancellationToken) =>
        db.Reports.CountAsync(r => r.ReporterId == reporterId && r.CreatedAt > since, cancellationToken);

    public async Task<IReadOnlyList<ReportRecord>> FindReportsAsync(IReadOnlyCollection<Guid> reportIds, CancellationToken cancellationToken)
    {
        var ids = reportIds.Distinct().Take(500).ToArray();
        return await (
            from r in db.Reports.AsNoTracking()
            where ids.Contains(r.Id)
            orderby r.CreatedAt
            select new ReportRecord(r.Id, r.ConversationId, r.ReporterId, r.ReportedUserId, r.MessageId, r.Reason, r.Details, r.Evidence, r.CreatedAt,
                r.SubjectKind, r.SubjectId, r.TitleEn, r.TitleMy))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task LockUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        // A 32-bit digest of the ID: two people sharing one only wait for each other, which is harmless.
        var bytes = userId.ToByteArray();
        var key = BitConverter.ToInt32(bytes, 0) ^ BitConverter.ToInt32(bytes, 4) ^ BitConverter.ToInt32(bytes, 8) ^ BitConverter.ToInt32(bytes, 12);
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({UserLockClass}, {key})", cancellationToken).ConfigureAwait(false);
    }

    public void AddConversation(Conversation conversation) => db.Conversations.Add(conversation);

    public void AddMessage(Message message) => db.Messages.Add(message);

    public void AddEdit(MessageEdit edit) => db.MessageEdits.Add(edit);

    public async Task<ILookup<Guid, MessageEdit>> EditsAsync(IReadOnlyCollection<Guid> messageIds, CancellationToken cancellationToken) =>
        (messageIds.Count == 0
            ? []
            : await db.MessageEdits.AsNoTracking().Where(e => messageIds.Contains(e.MessageId)).OrderBy(e => e.Number).ToListAsync(cancellationToken).ConfigureAwait(false))
        .ToLookup(e => e.MessageId);

    public void AddReport(ConversationReport report) => db.Reports.Add(report);

    public void AddReveal(ContactReveal reveal) => db.Reveals.Add(reveal);

    public void AddOutbox(MessagingOutboxMessage message) => db.Outbox.Add(message);

    public async Task RemoveAllOfAsync(Guid userId, CancellationToken cancellationToken)
    {
        // Messages go with their conversations (ON DELETE CASCADE). Unpublished events of those conversations are
        // dropped too: a push about a conversation that no longer exists is useless.
        var ids = await db.Conversations.Where(c => c.StarterId == userId || c.OwnerId == userId).Select(c => c.Id).ToArrayAsync(cancellationToken).ConfigureAwait(false);
        if (ids.Length > 0)
        {
            await db.Outbox.Where(o => ids.Contains(o.AggregateId) && EF.Property<DateTimeOffset?>(o, "PublishedAt") == null).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            await db.Conversations.Where(c => ids.Contains(c.Id)).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        }

        await db.Reveals.Where(r => r.UserId == userId || r.AdvertiserId == userId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);

        // The person's own reports stay as evidence of their cases, without the person (ADR-0019).
        await db.Reports.Where(r => r.ReporterId == userId).ExecuteUpdateAsync(u => u.SetProperty(r => r.ReporterId, (Guid?)null), cancellationToken).ConfigureAwait(false);
    }
}

internal sealed class MessagingRetention(MessagingDbContext db) : IMessagingRetention
{
    // One statement: a message sent meanwhile moves last_message_at, and the row is checked again after its lock.
    // Messages go with the conversation (ON DELETE CASCADE).
    public Task<int> EraseConversationsIdleSinceAsync(DateTimeOffset before, int limit, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync($"""
            DELETE FROM messaging.conversation c
            WHERE c.last_message_at < {before}
              AND c.id = ANY (ARRAY(SELECT id FROM messaging.conversation WHERE last_message_at < {before} ORDER BY last_message_at LIMIT {limit}))
            """, cancellationToken);

    public Task<int> EraseRevealsBeforeAsync(DateTimeOffset before, CancellationToken cancellationToken) =>
        db.Reveals.Where(r => r.RevealedAt < before).ExecuteDeleteAsync(cancellationToken);

    public Task<int> EraseReportsAsync(IReadOnlyCollection<Guid> reportIds, CancellationToken cancellationToken) =>
        reportIds.Count == 0 ? Task.FromResult(0) : db.Reports.Where(r => reportIds.Contains(r.Id)).ExecuteDeleteAsync(cancellationToken);
}

internal sealed class MessagingUnitOfWork(MessagingDbContext db) : IMessagingUnitOfWork
{
    public async Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        var strategy = db.Database.CreateExecutionStrategy();
        try
        {
            return await strategy.ExecuteAsync(
                work,
                static async (context, work, ct) =>
                {
                    var db = (MessagingDbContext)context;
                    db.ChangeTracker.Clear();
                    await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
                    var result = await work(ct).ConfigureAwait(false);
                    await db.SaveChangesAsync(ct).ConfigureAwait(false);
                    await transaction.CommitAsync(ct).ConfigureAwait(false);
                    return result;
                },
                verifySucceeded: null,
                cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation })
        {
            throw new MessagingDomainException("messaging.conflict", "The conversation was changed at the same time; try again.");
        }
    }
}
