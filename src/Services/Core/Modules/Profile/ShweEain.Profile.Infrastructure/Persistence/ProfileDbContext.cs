using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ShweEain.BuildingBlocks.Infrastructure.Persistence;
using ShweEain.Profile.Application;
using ShweEain.Profile.Domain;

namespace ShweEain.Profile.Infrastructure.Persistence;

/// <summary>
/// EF Core model of schema <c>profile</c> (DATABASE_DESIGN.md §3, Phases 11–12). Conventions from DATABASE_DESIGN.md
/// §1: snake_case names, enums as text with a CHECK constraint, no foreign keys to other schemas. Deviation: no
/// <c>version</c> column on <c>user_profile</c>; every write locks the row (<c>SELECT … FOR UPDATE</c>) instead.
/// No e-mail or credential is stored here (ADR-0004); phone numbers only as contacts the advertiser chose to offer.
/// </summary>
public sealed class ProfileDbContext(DbContextOptions<ProfileDbContext> options) : DbContext(options)
{
    public const string Schema = "profile";
    public const string MigrationsHistoryTable = "__ef_migrations_history";
    public const string ProfileKey = "pk_user_profile";
    public const string BlockPairIndex = "ux_user_block_user_id_blocked_user_id";
    public const string AdvertiserKey = "pk_advertiser_profile";
    public const string ContactValueIndex = "ux_contact_channel_user_id_kind_value";

    public DbSet<UserProfile> Profiles => Set<UserProfile>();

    public DbSet<UserBlock> Blocks => Set<UserBlock>();

    public DbSet<DeletedAccount> DeletedAccounts => Set<DeletedAccount>();

    public DbSet<OutboxMessage> Outbox => Set<OutboxMessage>();

    public DbSet<AdvertiserProfile> Advertisers => Set<AdvertiserProfile>();

    public DbSet<ContactMethod> Contacts => Set<ContactMethod>();

    public DbSet<DeclarationAcceptance> Acceptances => Set<DeclarationAcceptance>();

    public DbSet<DataLink> DataLinks => Set<DataLink>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);
        ConfigureProfile(modelBuilder.Entity<UserProfile>());
        ConfigureBlock(modelBuilder.Entity<UserBlock>());
        ConfigureDeleted(modelBuilder.Entity<DeletedAccount>());
        ConfigureOutbox(modelBuilder.Entity<OutboxMessage>());
        ConfigureAdvertiser(modelBuilder.Entity<AdvertiserProfile>());
        ConfigureContact(modelBuilder.Entity<ContactMethod>());
        ConfigureAcceptance(modelBuilder.Entity<DeclarationAcceptance>());
        ConfigureDataLink(modelBuilder.Entity<DataLink>());
    }

    /// <summary>Links for suspended people to their data (ADR-0032). Only the SHA-256 of the secret; gone with the profile.</summary>
    private static void ConfigureDataLink(EntityTypeBuilder<DataLink> e)
    {
        e.ToTable("data_link", t => t.HasCheckConstraint("ck_data_link_values", "octet_length(token_hash) = 32 AND downloads >= 0 AND expires_at > created_at"));
        e.HasKey(x => x.UserId).HasName("pk_data_link");
        e.Property(x => x.UserId).HasColumnName("user_id").ValueGeneratedNever();
        e.Property(x => x.TokenHash).HasColumnName("token_hash");
        e.Property(x => x.CreatedAt).HasColumnName("created_at");
        e.Property(x => x.ExpiresAt).HasColumnName("expires_at");
        e.Property(x => x.Downloads).HasColumnName("downloads");
        e.HasIndex(x => x.TokenHash).IsUnique().HasDatabaseName("ux_data_link_token_hash");
        e.HasOne<UserProfile>().WithOne().HasForeignKey<DataLink>(x => x.UserId).HasConstraintName("fk_data_link_user_profile").OnDelete(DeleteBehavior.Cascade);
    }

    /// <summary>Phase 12. Agents need a CEA number, other types have none (INV-09, also enforced in the domain).</summary>
    private static void ConfigureAdvertiser(EntityTypeBuilder<AdvertiserProfile> e)
    {
        e.ToTable("advertiser_profile", t =>
        {
            t.HasCheckConstraint("ck_advertiser_profile_kind", EnumText.CheckSql<AdvertiserKind>("advertiser_type"));
            t.HasCheckConstraint("ck_advertiser_profile_cea", "(advertiser_type = 'agent') = (cea_number IS NOT NULL)");
            t.HasCheckConstraint("ck_advertiser_profile_declarations", "(declarations_version IS NULL) = (declarations_accepted_at IS NULL)");
            t.HasCheckConstraint("ck_advertiser_profile_code_sends", "code_send_count >= 0 AND (code_send_count = 0 OR code_send_window_started_at IS NOT NULL)");
        });
        e.HasKey(x => x.UserId).HasName(AdvertiserKey);
        e.Property(x => x.UserId).HasColumnName("user_id").ValueGeneratedNever();
        e.Property(x => x.Kind).HasColumnName("advertiser_type").HasMaxLength(30).HasConversion(EnumText.Converter<AdvertiserKind>());
        e.Property(x => x.CeaNumber).HasColumnName("cea_number").HasMaxLength(12);
        e.Property(x => x.DeclarationsVersion).HasColumnName("declarations_version");
        e.Property(x => x.DeclarationsAcceptedAt).HasColumnName("declarations_accepted_at");
        e.Property(x => x.EmailVerifiedAt).HasColumnName("email_verified_at");
        e.Property(x => x.CodeSendCount).HasColumnName("code_send_count");
        e.Property(x => x.CodeSendWindowStartedAt).HasColumnName("code_send_window_started_at");
        e.Property(x => x.CreatedAt).HasColumnName("created_at");
        e.Property(x => x.UpdatedAt).HasColumnName("updated_at");
    }

    /// <summary>Phase 12. Only a salted hash of the current code is stored, never the code.</summary>
    private static void ConfigureContact(EntityTypeBuilder<ContactMethod> e)
    {
        e.ToTable("contact_channel", t =>
        {
            t.HasCheckConstraint("ck_contact_channel_kind", EnumText.CheckSql<ContactKind>("kind"));
            t.HasCheckConstraint("ck_contact_channel_code", "(code_hash IS NULL) = (code_expires_at IS NULL) AND (code_hash IS NULL) = (code_salt IS NULL)");
            t.HasCheckConstraint("ck_contact_channel_counts", "code_attempts >= 0 AND send_count >= 0");
        });
        e.HasKey(x => x.Id).HasName("pk_contact_channel");
        e.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        e.Property(x => x.UserId).HasColumnName("user_id");
        e.Property(x => x.Kind).HasColumnName("kind").HasMaxLength(20).HasConversion(EnumText.Converter<ContactKind>());
        e.Property(x => x.Value).HasColumnName("value").HasMaxLength(40);
        e.Property(x => x.ShowOnListings).HasColumnName("show_on_listings");
        e.Property(x => x.VerifiedAt).HasColumnName("verified_at");
        e.Property(x => x.CodeHash).HasColumnName("code_hash");
        e.Property(x => x.CodeSalt).HasColumnName("code_salt");
        e.Property(x => x.CodeExpiresAt).HasColumnName("code_expires_at");
        e.Property(x => x.CodeAttempts).HasColumnName("code_attempts");
        e.Property(x => x.CodeSentAt).HasColumnName("code_sent_at");
        e.Property(x => x.SendCount).HasColumnName("send_count");
        e.Property(x => x.SendWindowStartedAt).HasColumnName("send_window_started_at");
        e.Property(x => x.CreatedAt).HasColumnName("created_at");
        e.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        e.Ignore(x => x.IsVerified);
        e.Ignore(x => x.CanVerify);
        e.Ignore(x => x.VisibleToTenants);
        e.HasIndex(x => new { x.UserId, x.Kind, x.Value }).IsUnique().HasDatabaseName(ContactValueIndex);
    }

    private static void ConfigureAcceptance(EntityTypeBuilder<DeclarationAcceptance> e)
    {
        e.ToTable("declaration_acceptance", t => t.HasCheckConstraint("ck_declaration_acceptance_version", "version > 0"));
        e.HasKey(x => new { x.UserId, x.Version, x.AcceptedAt }).HasName("pk_declaration_acceptance");
        e.Property(x => x.UserId).HasColumnName("user_id");
        e.Property(x => x.Version).HasColumnName("version");
        e.Property(x => x.AcceptedAt).HasColumnName("accepted_at");
    }

    private static void ConfigureProfile(EntityTypeBuilder<UserProfile> e)
    {
        e.ToTable("user_profile", t =>
        {
            t.HasCheckConstraint("ck_user_profile_language", EnumText.CheckSql<Language>("language"));
            t.HasCheckConstraint("ck_user_profile_appearance", EnumText.CheckSql<Appearance>("appearance"));
            t.HasCheckConstraint("ck_user_profile_deletion", "(deletion_requested_at IS NULL) = (deletion_scheduled_for IS NULL) AND (deletion_started_at IS NULL OR deletion_scheduled_for IS NOT NULL)");
            t.HasCheckConstraint("ck_user_profile_terms", "(terms_version IS NULL) = (terms_accepted_at IS NULL) AND terms_version > 0");
            t.HasCheckConstraint("ck_user_profile_blocks_version", "blocks_version >= 0");
            t.HasCheckConstraint("ck_user_profile_deletion_attempts", "deletion_attempts >= 0");
        });
        e.HasKey(x => x.UserId).HasName(ProfileKey);
        e.Property(x => x.UserId).HasColumnName("user_id").ValueGeneratedNever();
        e.Property(x => x.DisplayName).HasColumnName("display_name").HasMaxLength(400);
        e.Property(x => x.TermsVersion).HasColumnName("terms_version");
        e.Property(x => x.TermsAcceptedAt).HasColumnName("terms_accepted_at");
        e.Property(x => x.Language).HasColumnName("language").HasMaxLength(10).HasConversion(EnumText.Converter<Language>());
        e.Property(x => x.Appearance).HasColumnName("appearance").HasMaxLength(10).HasConversion(EnumText.Converter<Appearance>());
        e.ComplexProperty(x => x.Notifications, n =>
        {
            n.Property(p => p.SavedSearchAlerts).HasColumnName("notify_saved_search_alerts");
            n.Property(p => p.Messages).HasColumnName("notify_messages");
            n.Property(p => p.ListingReminders).HasColumnName("notify_listing_reminders");
        });
        e.Property(x => x.MarketingConsentAt).HasColumnName("marketing_consent_at");
        e.Property(x => x.BlocksVersion).HasColumnName("blocks_version");
        e.Property(x => x.DeletionRequestedAt).HasColumnName("deletion_requested_at");
        e.Property(x => x.DeletionScheduledFor).HasColumnName("deletion_scheduled_for");
        e.Property(x => x.DeletionStartedAt).HasColumnName("deletion_started_at");
        e.Property(x => x.DeletionListingsHiddenAt).HasColumnName("deletion_listings_hidden_at");
        e.Property(x => x.DeletionAttempts).HasColumnName("deletion_attempts");
        e.Property(x => x.DeletionRetryAt).HasColumnName("deletion_retry_at");
        e.Property(x => x.SuspendedAt).HasColumnName("suspended_at");
        e.Property(x => x.CreatedAt).HasColumnName("created_at");
        e.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        e.Ignore(x => x.DeletionPending);
        e.Ignore(x => x.IsSuspended);
        e.Ignore(x => x.Restricted);
        e.HasIndex(x => x.DeletionScheduledFor).HasDatabaseName("ix_user_profile_deletion_due").HasFilter("deletion_scheduled_for IS NOT NULL");
    }

    private static void ConfigureBlock(EntityTypeBuilder<UserBlock> e)
    {
        e.ToTable("user_block", t => t.HasCheckConstraint("ck_user_block_not_self", "user_id <> blocked_user_id"));
        e.HasKey(x => x.Id).HasName("pk_user_block");
        e.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        e.Property(x => x.UserId).HasColumnName("user_id");
        e.Property(x => x.BlockedUserId).HasColumnName("blocked_user_id");
        e.Property(x => x.SourceListingId).HasColumnName("source_listing_id");
        e.Property(x => x.CreatedAt).HasColumnName("created_at");
        e.HasIndex(x => new { x.UserId, x.BlockedUserId }).IsUnique().HasDatabaseName(BlockPairIndex);
    }

    private static void ConfigureDeleted(EntityTypeBuilder<DeletedAccount> e)
    {
        e.ToTable("deleted_account");
        e.HasKey(x => x.UserId).HasName("pk_deleted_account");
        e.Property(x => x.UserId).HasColumnName("user_id").ValueGeneratedNever();
        e.Property(x => x.RequestedAt).HasColumnName("requested_at");
        e.Property(x => x.DeletedAt).HasColumnName("deleted_at");
    }

    /// <summary>Transactional outbox (ADR-0005), same shape as <c>listing.outbox</c>.</summary>
    private static void ConfigureOutbox(EntityTypeBuilder<OutboxMessage> e)
    {
        e.ToTable("outbox", t => t.HasCheckConstraint("ck_outbox_priority", "priority IN ('normal', 'visibility')"));
        e.HasKey(x => x.Id).HasName("pk_outbox");
        e.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        e.Property(x => x.EventType).HasColumnName("event_type").HasMaxLength(80);
        e.Property(x => x.EventVersion).HasColumnName("event_version");
        e.Property(x => x.AggregateId).HasColumnName("aggregate_id");
        e.Property(x => x.AggregateVersion).HasColumnName("aggregate_version");
        e.Property(x => x.Priority).HasColumnName("priority").HasMaxLength(20);
        e.Property(x => x.Payload).HasColumnName("payload").HasColumnType("jsonb");
        e.Property(x => x.OccurredAt).HasColumnName("occurred_at");
        e.Property<DateTimeOffset?>("PublishedAt").HasColumnName("published_at");
        e.Property<int>("Attempts").HasColumnName("attempts").HasDefaultValue(0);
        e.HasIndex(x => x.OccurredAt).HasDatabaseName("ix_outbox_unpublished").HasFilter("published_at IS NULL");
    }
}
