using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using ShweEain.BuildingBlocks.Infrastructure.Persistence;
using ShweEain.Messaging.Infrastructure.Persistence;

namespace ShweEain.Messaging.Infrastructure;

internal sealed class MessagingPersonalData(MessagingDbContext db) : IPersonalDataSource
{
    public async Task<IReadOnlyList<PersonalDataSection>> ReadAsync(PersonalDataRequest request, CancellationToken cancellationToken) =>
    [
        await db.ReadPersonalDataAsync("conversations", $"""
            SELECT COALESCE(jsonb_agg(jsonb_build_object('id', c.id, 'aboutKind', c.subject_kind, 'aboutId', c.subject_id, 'titleEn', c.title_en, 'titleMy', c.title_my,
              'startedByMe', c.starter_id = {request.UserId}, 'createdAt', c.created_at, 'lastMessageAt', c.last_message_at,
              'pinnedAt', CASE WHEN c.starter_id = {request.UserId} THEN c.starter_pinned_at ELSE c.owner_pinned_at END) ORDER BY c.created_at), '[]')::text AS "Value"
            FROM messaging.conversation c WHERE c.starter_id = {request.UserId} OR c.owner_id = {request.UserId}
            """, cancellationToken).ConfigureAwait(false),
        await db.ReadPersonalDataAsync("chatReactions", $"""
            SELECT COALESCE(jsonb_agg(jsonb_build_object('conversationId', m.conversation_id, 'messageSentAt', m.sent_at, 'toMyOwnMessage', m.sender_id = {request.UserId},
              'reaction', CASE WHEN m.sender_id = {request.UserId} THEN m.sender_reaction ELSE m.recipient_reaction END) ORDER BY m.conversation_id, m.seq), '[]')::text AS "Value"
            FROM messaging.conversation c JOIN messaging.message m ON m.conversation_id = c.id
            WHERE (c.starter_id = {request.UserId} OR c.owner_id = {request.UserId})
              AND CASE WHEN m.sender_id = {request.UserId} THEN m.sender_reaction ELSE m.recipient_reaction END IS NOT NULL
            """, cancellationToken).ConfigureAwait(false),
        await db.ReadPersonalDataAsync("chatStars", $"""
            SELECT COALESCE(jsonb_agg(jsonb_build_object('conversationId', m.conversation_id, 'messageSentAt', m.sent_at, 'onMyOwnMessage', m.sender_id = {request.UserId},
              'starredAt', CASE WHEN m.sender_id = {request.UserId} THEN m.sender_starred_at ELSE m.recipient_starred_at END) ORDER BY m.conversation_id, m.seq), '[]')::text AS "Value"
            FROM messaging.conversation c JOIN messaging.message m ON m.conversation_id = c.id
            WHERE (c.starter_id = {request.UserId} OR c.owner_id = {request.UserId})
              AND CASE WHEN m.sender_id = {request.UserId} THEN m.sender_starred_at ELSE m.recipient_starred_at END IS NOT NULL
            """, cancellationToken).ConfigureAwait(false),
        await db.ReadPersonalDataAsync("contactsRevealed", $"""
            SELECT COALESCE(jsonb_agg(jsonb_build_object('listingId', listing_id, 'revealedAt', revealed_at) ORDER BY revealed_at), '[]')::text AS "Value"
            FROM messaging.contact_reveal WHERE user_id = {request.UserId}
            """, cancellationToken).ConfigureAwait(false),
        await db.ReadPersonalDataAsync("chatReports", $"""
            SELECT COALESCE(jsonb_agg(jsonb_build_object('conversationId', conversation_id, 'reason', reason, 'details', details, 'createdAt', created_at) ORDER BY created_at), '[]')::text AS "Value"
            FROM messaging.report WHERE reporter_id = {request.UserId}
            """, cancellationToken).ConfigureAwait(false),
    ];
}

/// <summary>The messages the person wrote; what others wrote to them is not theirs to export.</summary>
internal sealed class SentMessagesPersonalData(MessagingDbContext db) : IPersonalDataPages
{
    private const int PageSize = 500;

    public string FileName => "messages.json";

    public async IAsyncEnumerable<string> ReadAsync(Guid userId, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var conversations = await db.Conversations.AsNoTracking().Where(c => c.StarterId == userId || c.OwnerId == userId)
            .OrderBy(c => c.CreatedAt).ThenBy(c => c.Id).Select(c => c.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var conversation in conversations)
        {
            long? after = 0;
            while (after is not null)
            {
                var page = await db.Database.SqlQuery<Page>($"""
                    SELECT jsonb_agg(jsonb_build_object('conversationId', m.conversation_id, 'sentAt', m.sent_at, 'body', m.body, 'deletedAt', m.deleted_at,
                      'edits', (SELECT COALESCE(jsonb_agg(jsonb_build_object('editedAt', e.edited_at, 'body', e.body) ORDER BY e.number), '[]') FROM messaging.message_edit e WHERE e.message_id = m.id)) ORDER BY m.seq)::text AS "Json", max(m.seq)::bigint AS "LastSeq"
                    FROM (SELECT * FROM messaging.message WHERE conversation_id = {conversation} AND sender_id = {userId} AND seq > {after} ORDER BY seq LIMIT {PageSize}) m
                    """).SingleAsync(cancellationToken).ConfigureAwait(false);
                if (page.Json is not null)
                {
                    yield return page.Json;
                }

                after = page.LastSeq;
            }
        }
    }

    private sealed record Page(string? Json, long? LastSeq);
}
