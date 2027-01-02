using Microsoft.EntityFrameworkCore;
using ShweEain.BuildingBlocks.Infrastructure.Persistence;
using ShweEain.Messaging.Application;
using ShweEain.Messaging.Domain;

namespace ShweEain.Messaging.Infrastructure.Persistence;

/// <summary>
/// EF Core model of schema <c>messaging</c> (DATABASE_DESIGN.md §6, Phase 17, ADR-0017): conversations, their messages,
/// reports, contact reveals and the outbox. Enum values are snake_case text with CHECK constraints.
/// </summary>
public sealed class MessagingDbContext(DbContextOptions<MessagingDbContext> options) : DbContext(options)
{
    public const string Schema = "messaging";
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    public DbSet<Conversation> Conversations => Set<Conversation>();

    public DbSet<Message> Messages => Set<Message>();

    public DbSet<MessageEdit> MessageEdits => Set<MessageEdit>();

    public DbSet<ConversationReport> Reports => Set<ConversationReport>();

    public DbSet<ContactReveal> Reveals => Set<ContactReveal>();

    /// <summary>Integration events (<c>messaging.outbox</c> → <c>messaging.events</c>, ADR-0017).</summary>
    public DbSet<MessagingOutboxMessage> Outbox => Set<MessagingOutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);

        var o = modelBuilder.Entity<MessagingOutboxMessage>();
        o.ToTable("outbox", t => t.HasCheckConstraint("ck_outbox_priority", "priority IN ('normal', 'visibility')"));
        o.HasKey(x => x.Id).HasName("pk_outbox");
        o.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        o.Property(x => x.EventType).HasColumnName("event_type").HasMaxLength(80);
        o.Property(x => x.EventVersion).HasColumnName("event_version");
        o.Property(x => x.AggregateId).HasColumnName("aggregate_id");
        o.Property(x => x.AggregateVersion).HasColumnName("aggregate_version");
        o.Property(x => x.Priority).HasColumnName("priority").HasMaxLength(20);
        o.Property(x => x.Payload).HasColumnName("payload").HasColumnType("jsonb");
        o.Property(x => x.OccurredAt).HasColumnName("occurred_at");
        o.Property<DateTimeOffset?>("PublishedAt").HasColumnName("published_at");
        o.Property<int>("Attempts").HasColumnName("attempts").HasDefaultValue(0);
        o.HasIndex(x => x.OccurredAt).HasDatabaseName("ix_outbox_unpublished").HasFilter("published_at IS NULL");

        var c = modelBuilder.Entity<Conversation>();
        c.ToTable("conversation", t =>
        {
            t.HasCheckConstraint("ck_conversation_subject_kind", EnumText.CheckSql<SubjectKind>("subject_kind"));
            t.HasCheckConstraint("ck_conversation_participants", "starter_id <> owner_id");
            t.HasCheckConstraint("ck_conversation_seq", "last_seq >= 0 AND starter_read_seq BETWEEN 0 AND last_seq AND owner_read_seq BETWEEN 0 AND last_seq AND starter_notified_seq BETWEEN 0 AND last_seq AND owner_notified_seq BETWEEN 0 AND last_seq");
        });
        c.HasKey(x => x.Id).HasName("pk_conversation");
        c.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        c.Property(x => x.SubjectKind).HasColumnName("subject_kind").HasMaxLength(40).HasConversion(EnumText.Converter<SubjectKind>());
        c.Property(x => x.SubjectId).HasColumnName("subject_id");
        c.Property(x => x.StarterId).HasColumnName("starter_id");
        c.Property(x => x.OwnerId).HasColumnName("owner_id");
        c.Property(x => x.TitleEn).HasColumnName("title_en").HasMaxLength(Conversation.MaxTitleLength);
        c.Property(x => x.TitleMy).HasColumnName("title_my").HasMaxLength(Conversation.MaxTitleLength);
        c.Property(x => x.CreatedAt).HasColumnName("created_at");
        c.Property(x => x.LastMessageAt).HasColumnName("last_message_at");
        c.Property(x => x.LastSeq).HasColumnName("last_seq");
        c.Property(x => x.StarterReadSeq).HasColumnName("starter_read_seq");
        c.Property(x => x.OwnerReadSeq).HasColumnName("owner_read_seq");
        c.Property(x => x.StarterNotifiedSeq).HasColumnName("starter_notified_seq");
        c.Property(x => x.OwnerNotifiedSeq).HasColumnName("owner_notified_seq");
        c.Property(x => x.StarterNotifiedAt).HasColumnName("starter_notified_at");
        c.Property(x => x.OwnerNotifiedAt).HasColumnName("owner_notified_at");
        c.Property(x => x.StarterHiddenAt).HasColumnName("starter_hidden_at");
        c.Property(x => x.OwnerHiddenAt).HasColumnName("owner_hidden_at");
        c.Property(x => x.StarterPinnedAt).HasColumnName("starter_pinned_at");
        c.Property(x => x.OwnerPinnedAt).HasColumnName("owner_pinned_at");
        c.HasIndex(x => new { x.SubjectKind, x.SubjectId, x.StarterId }).IsUnique().HasDatabaseName("ux_conversation_subject_starter");
        c.HasIndex(x => new { x.StarterId, x.LastMessageAt, x.Id }).HasDatabaseName("ix_conversation_starter_recent").IsDescending(false, true, true);
        c.HasIndex(x => new { x.OwnerId, x.LastMessageAt, x.Id }).HasDatabaseName("ix_conversation_owner_recent").IsDescending(false, true, true);
        c.HasIndex(x => x.LastMessageAt).HasDatabaseName("ix_conversation_last_message");
        c.HasIndex(x => new { x.StarterId, x.CreatedAt }).HasDatabaseName("ix_conversation_starter_created");

        var m = modelBuilder.Entity<Message>();
        m.ToTable("message", t =>
        {
            t.HasCheckConstraint("ck_message_seq", "seq >= 1");
            t.HasCheckConstraint("ck_message_body", "char_length(body) BETWEEN 1 AND 10000");
            t.HasCheckConstraint("ck_message_edited", "(edit_count = 0 AND edited_body IS NULL AND edited_at IS NULL) OR (edit_count > 0 AND char_length(edited_body) BETWEEN 1 AND 10000 AND edited_at IS NOT NULL)");
            t.HasCheckConstraint("ck_message_reply_to", "reply_to_seq BETWEEN 1 AND seq - 1");
            t.HasCheckConstraint("ck_message_sender_reaction", EnumText.CheckSql<MessageReaction>("sender_reaction"));
            t.HasCheckConstraint("ck_message_recipient_reaction", EnumText.CheckSql<MessageReaction>("recipient_reaction"));
        });
        m.HasKey(x => x.Id).HasName("pk_message");
        m.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        m.Property(x => x.ConversationId).HasColumnName("conversation_id");
        m.Property(x => x.Seq).HasColumnName("seq");
        m.Property(x => x.SenderId).HasColumnName("sender_id");
        m.Property(x => x.Body).HasColumnName("body");
        m.Property(x => x.SentAt).HasColumnName("sent_at");
        m.Property(x => x.ReplyToSeq).HasColumnName("reply_to_seq");
        m.Property(x => x.SenderReaction).HasColumnName("sender_reaction").HasMaxLength(20).HasConversion(EnumText.Converter<MessageReaction>());
        m.Property(x => x.RecipientReaction).HasColumnName("recipient_reaction").HasMaxLength(20).HasConversion(EnumText.Converter<MessageReaction>());
        m.Property(x => x.HiddenForSender).HasColumnName("hidden_for_sender").HasDefaultValue(false);
        m.Property(x => x.HiddenForRecipient).HasColumnName("hidden_for_recipient").HasDefaultValue(false);
        m.Property(x => x.SenderStarredAt).HasColumnName("sender_starred_at");
        m.Property(x => x.RecipientStarredAt).HasColumnName("recipient_starred_at");
        m.Property(x => x.EditedBody).HasColumnName("edited_body");
        m.Property(x => x.EditedAt).HasColumnName("edited_at");
        m.Property(x => x.EditCount).HasColumnName("edit_count").HasDefaultValue(0);
        m.Property(x => x.DeletedAt).HasColumnName("deleted_at");
        m.HasIndex(x => new { x.ConversationId, x.Seq }).IsUnique().HasDatabaseName("ux_message_conversation_seq");
        m.HasIndex(x => x.ConversationId).HasDatabaseName("ix_message_starred").HasFilter("sender_starred_at IS NOT NULL OR recipient_starred_at IS NOT NULL");
        m.HasOne<Conversation>().WithMany().HasForeignKey(x => x.ConversationId).HasConstraintName("fk_message_conversation").OnDelete(DeleteBehavior.Cascade);

        var e = modelBuilder.Entity<MessageEdit>();
        e.ToTable("message_edit", t =>
        {
            t.HasCheckConstraint("ck_message_edit_number", "number >= 1");
            t.HasCheckConstraint("ck_message_edit_body", "char_length(body) BETWEEN 1 AND 10000");
        });
        e.HasKey(x => new { x.MessageId, x.Number }).HasName("pk_message_edit");
        e.Property(x => x.MessageId).HasColumnName("message_id");
        e.Property(x => x.Number).HasColumnName("number").ValueGeneratedNever();
        e.Property(x => x.Body).HasColumnName("body");
        e.Property(x => x.EditedAt).HasColumnName("edited_at");
        e.HasOne<Message>().WithMany().HasForeignKey(x => x.MessageId).HasConstraintName("fk_message_edit_message").OnDelete(DeleteBehavior.Cascade);

        // Reports outlive the conversation (evidence for moderation, Phase 20): no foreign key.
        var r = modelBuilder.Entity<ConversationReport>();
        r.ToTable("report", t =>
        {
            t.HasCheckConstraint("ck_report_reason", EnumText.CheckSql<ReportReason>("reason"));
            t.HasCheckConstraint("ck_report_subject_kind", EnumText.CheckSql<SubjectKind>("subject_kind"));
        });
        r.HasKey(x => x.Id).HasName("pk_report");
        r.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        r.Property(x => x.ConversationId).HasColumnName("conversation_id");
        r.Property(x => x.ReporterId).HasColumnName("reporter_id");
        r.Property(x => x.ReportedUserId).HasColumnName("reported_user_id");
        r.Property(x => x.MessageId).HasColumnName("message_id");
        r.Property(x => x.Reason).HasColumnName("reason").HasMaxLength(40).HasConversion(EnumText.Converter<ReportReason>());
        r.Property(x => x.Details).HasColumnName("details").HasMaxLength(ConversationReport.MaxDetailsLength);
        r.Property(x => x.SubjectKind).HasColumnName("subject_kind").HasMaxLength(20).HasConversion(EnumText.Converter<SubjectKind>());
        r.Property(x => x.SubjectId).HasColumnName("subject_id");
        r.Property(x => x.TitleEn).HasColumnName("title_en").HasMaxLength(Conversation.MaxTitleLength);
        r.Property(x => x.TitleMy).HasColumnName("title_my").HasMaxLength(Conversation.MaxTitleLength);
        r.Property(x => x.Evidence).HasColumnName("evidence");
        r.Property(x => x.CreatedAt).HasColumnName("created_at");
        r.HasIndex(x => x.ReporterId).HasDatabaseName("ix_report_reporter");
        r.HasIndex(x => new { x.ReportedUserId, x.CreatedAt }).HasDatabaseName("ix_report_reported");

        var v = modelBuilder.Entity<ContactReveal>();
        v.ToTable("contact_reveal");
        v.HasKey(x => new { x.UserId, x.ListingId }).HasName("pk_contact_reveal");
        v.Property(x => x.UserId).HasColumnName("user_id");
        v.Property(x => x.ListingId).HasColumnName("listing_id");
        v.Property(x => x.AdvertiserId).HasColumnName("advertiser_id");
        v.Property(x => x.RevealedAt).HasColumnName("revealed_at");
        v.HasIndex(x => new { x.UserId, x.RevealedAt }).HasDatabaseName("ix_contact_reveal_user_recent");
        v.HasIndex(x => x.RevealedAt).HasDatabaseName("ix_contact_reveal_revealed");
        v.HasIndex(x => x.AdvertiserId).HasDatabaseName("ix_contact_reveal_advertiser");
    }
}
