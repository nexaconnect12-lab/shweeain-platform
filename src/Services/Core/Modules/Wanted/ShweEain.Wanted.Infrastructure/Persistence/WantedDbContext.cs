using Microsoft.EntityFrameworkCore;
using ShweEain.BuildingBlocks.Infrastructure.Persistence;
using ShweEain.Wanted.Application;
using ShweEain.Wanted.Domain;

namespace ShweEain.Wanted.Infrastructure.Persistence;

/// <summary>
/// EF Core model of schema <c>wanted</c> (DATABASE_DESIGN.md §4, Phase 15): <c>wanted_ad</c>. Criteria are flat columns
/// (arrays for sets) so browse and matching can filter in SQL; enum values are snake_case text with CHECK constraints.
/// </summary>
public sealed class WantedDbContext(DbContextOptions<WantedDbContext> options) : DbContext(options)
{
    public const string Schema = "wanted";
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    public DbSet<WantedAd> Ads => Set<WantedAd>();

    /// <summary>Integration events (<c>wanted.outbox</c> → <c>wanted.events</c>, ADR-0016).</summary>
    public DbSet<WantedOutboxMessage> Outbox => Set<WantedOutboxMessage>();

    /// <summary>
    /// Writes the current state of every added, changed or deleted ad to the outbox in the same transaction (ADR-0016),
    /// so the Search service's copy follows every path that changes an ad, the maintenance worker's included.
    /// </summary>
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        foreach (var entry in ChangeTracker.Entries<WantedAd>().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToList())
        {
            Outbox.Add(WantedEvents.For(entry.Entity, entry.State == EntityState.Deleted));
        }

        return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken).ConfigureAwait(false);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess) =>
        throw new NotSupportedException("Use SaveChangesAsync, which writes the outbox.");

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);
        var o = modelBuilder.Entity<WantedOutboxMessage>();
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

        var e = modelBuilder.Entity<WantedAd>();
        e.ToTable("wanted_ad", t =>
        {
            t.HasCheckConstraint("ck_wanted_ad_kind", EnumText.CheckSql<WantedKind>("kind"));
            t.HasCheckConstraint("ck_wanted_ad_state", EnumText.CheckSql<WantedState>("state"));
            t.HasCheckConstraint("ck_wanted_ad_budget_basis", "budget_basis IS NULL OR " + EnumText.CheckSql<PriceBasis>("budget_basis"));
            t.HasCheckConstraint("ck_wanted_ad_budget", "budget_max IS NULL OR (budget_max > 0 AND budget_currency IS NOT NULL AND budget_basis IS NOT NULL AND move_in IS NOT NULL)");
            t.HasCheckConstraint("ck_wanted_ad_kind_content", "(kind = 'existing_tenant_seeking') = (linked_listing_id IS NOT NULL) AND (kind = 'existing_tenant_seeking') = (budget_max IS NULL)");
            t.HasCheckConstraint("ck_wanted_ad_group_size", "group_size IS NULL OR group_size BETWEEN 1 AND 8");
            t.HasCheckConstraint("ck_wanted_ad_description", "description_my IS NOT NULL OR description_en IS NOT NULL");
            t.HasCheckConstraint("ck_wanted_ad_sets", "cardinality(station_ids) <= 20 AND cardinality(line_codes) <= 10 AND cardinality(about_me) <= 10 AND cardinality(looking_for) <= 10 AND cardinality(preferred_amenity_ids) <= 20 AND cardinality(area_ids) <= 20");
            t.HasCheckConstraint("ck_wanted_ad_version", "version >= 1");
        });
        e.HasKey(x => x.Id).HasName("pk_wanted_ad");
        e.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        e.Property(x => x.OwnerId).HasColumnName("owner_id");
        e.Property(x => x.CountryCode).HasColumnName("country_code").HasColumnType("char(2)");
        e.Property(x => x.Kind).HasColumnName("kind").HasMaxLength(40).HasConversion(EnumText.Converter<WantedKind>());
        e.Property(x => x.State).HasColumnName("state").HasMaxLength(20).HasConversion(EnumText.Converter<WantedState>());
        e.Property(x => x.LinkedListingId).HasColumnName("linked_listing_id");
        e.Property(x => x.DescriptionMy).HasColumnName("description_my").HasMaxLength(5000);
        e.Property(x => x.DescriptionEn).HasColumnName("description_en").HasMaxLength(5000);
        e.Property(x => x.CreatedAt).HasColumnName("created_at");
        e.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        e.Property(x => x.PublishedAt).HasColumnName("published_at");
        e.Property(x => x.ExpiresAt).HasColumnName("expires_at");
        e.Property(x => x.RepostedAt).HasColumnName("reposted_at");
        e.Property(x => x.FreshAt).HasColumnName("fresh_at");
        e.Property(x => x.RepostCount).HasColumnName("repost_count");
        e.Property(x => x.FoundAt).HasColumnName("found_at");
        e.Property(x => x.DeletedAt).HasColumnName("deleted_at");
        e.Property(x => x.OwnerDeletedAt).HasColumnName("owner_deleted_at");
        e.Property(x => x.RemovedAt).HasColumnName("removed_at");
        e.Property(x => x.Version).HasColumnName("version").IsConcurrencyToken();

        e.Property<int[]>(Fields.StationIds).HasColumnName("station_ids");
        e.Property<string[]>(Fields.LineCodes).HasColumnName("line_codes");
        e.Property<int?>("_maxDistanceM").HasColumnName("max_distance_m");
        e.Property<decimal?>(Fields.BudgetMax).HasColumnName("budget_max").HasPrecision(12, 2);
        e.Property<string?>(Fields.BudgetCurrency).HasColumnName("budget_currency").HasColumnType("char(3)");
        e.Property<string?>(Fields.BudgetBasis).HasColumnName("budget_basis").HasMaxLength(20);
        e.Property<decimal?>("_maxDeposit").HasColumnName("max_deposit").HasPrecision(14, 2);
        e.Property<string[]>("_roomTypes").HasColumnName("room_types");
        e.Property<string[]>("_arrangements").HasColumnName("arrangements");
        e.Property<string[]>("_propertyTypes").HasColumnName("property_types");
        e.Property<string[]>("_cooking").HasColumnName("cooking");
        e.Property<int?>("_groupSize").HasColumnName("group_size");
        e.Property<int?>("_maxSharing").HasColumnName("max_sharing");
        e.Property<DateOnly?>("_moveIn").HasColumnName("move_in");
        e.Property<int?>("_flexibleDays").HasColumnName("flexible_days");
        e.Property<int?>("_leaseMonths").HasColumnName("lease_months");
        e.Property<int[]>("_areaIds").HasColumnName("area_ids");
        e.Property<int[]>("_preferredAmenityIds").HasColumnName("preferred_amenity_ids");
        e.Property<string[]>("_aboutMe").HasColumnName("about_me");
        e.Property<string[]>("_lookingFor").HasColumnName("looking_for");
        e.Property<string[]>("_contactChannels").HasColumnName("contact_channels");
        e.Property<string[]>("_reviewFlags").HasColumnName("review_flags");

        e.HasIndex(x => x.OwnerId).HasDatabaseName("ix_wanted_ad_owner_id");
        // Browse and matching read live ads freshest first.
        e.HasIndex(x => new { x.CountryCode, x.FreshAt, x.Id })
            .IsDescending(false, true, true)
            .HasFilter("state = 'active' AND deleted_at IS NULL")
            .HasDatabaseName("ix_wanted_ad_live");
        e.HasIndex(x => x.ExpiresAt).HasFilter("state = 'active'").HasDatabaseName("ix_wanted_ad_expiry");
        e.HasIndex(x => x.UpdatedAt).HasFilter("state = 'pending_review' AND deleted_at IS NULL").HasDatabaseName("ix_wanted_ad_review");
        e.HasIndex(Fields.StationIds).HasMethod("gin").HasDatabaseName("ix_wanted_ad_station_ids");
    }

    /// <summary>Names of field-only properties used in queries.</summary>
    internal static class Fields
    {
        public const string StationIds = "_stationIds";
        public const string LineCodes = "_lineCodes";
        public const string BudgetMax = "_budgetMax";
        public const string BudgetCurrency = "_budgetCurrency";
        public const string BudgetBasis = "_budgetBasis";
    }
}
