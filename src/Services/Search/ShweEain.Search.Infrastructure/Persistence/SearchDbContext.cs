using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NetTopologySuite.Geometries;
using NpgsqlTypes;

namespace ShweEain.Search.Infrastructure.Persistence;

/// <summary>
/// EF Core model of schema <c>search</c> (DATABASE_DESIGN.md §4; Phase 07 deviations listed there). Only active,
/// visible listings are stored: hidden ones are deleted, and <c>index_state</c> remembers the last applied version so a
/// late event cannot bring them back. Column names are the snake_case of the property names.
/// </summary>
public sealed class SearchDbContext(DbContextOptions<SearchDbContext> options) : DbContext(options)
{
    public const string Schema = "search";
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    public DbSet<IndexedListing> Listings => Set<IndexedListing>();

    public DbSet<IndexState> IndexStates => Set<IndexState>();

    public DbSet<SearchArea> Areas => Set<SearchArea>();

    public DbSet<SearchTransitLine> TransitLines => Set<SearchTransitLine>();

    public DbSet<SearchTransitStation> TransitStations => Set<SearchTransitStation>();

    public DbSet<SearchStationLine> StationLines => Set<SearchStationLine>();

    public DbSet<SearchPostalPoint> PostalPoints => Set<SearchPostalPoint>();

    public DbSet<ListingStationDistance> StationDistances => Set<ListingStationDistance>();

    public DbSet<IndexSetting> IndexSettings => Set<IndexSetting>();

    /// <summary>Who each signed-in user blocked (replicated from <c>profile.blocks_changed</c>, K-40).</summary>
    public DbSet<UserBlockRow> UserBlocks => Set<UserBlockRow>();

    public DbSet<UserBlockState> UserBlockStates => Set<UserBlockState>();

    /// <summary>Each advertiser's type and the kinds of confirmed contact tenants can see (replicated from <c>profile.advertiser_changed</c>, K-38).</summary>
    public DbSet<AdvertiserReplica> Advertisers => Set<AdvertiserReplica>();

    /// <summary>Schema of the Saved Search &amp; Alerts context, hosted by the Search service (ADR-0016).</summary>
    public const string AlertSchema = "alert";

    public DbSet<SavedListingRow> SavedListings => Set<SavedListingRow>();

    public DbSet<SavedSearchRow> SavedSearches => Set<SavedSearchRow>();

    public DbSet<ListingCandidate> ListingCandidates => Set<ListingCandidate>();

    public DbSet<WantedCandidate> WantedCandidates => Set<WantedCandidate>();

    public DbSet<AlertDelivery> AlertDeliveries => Set<AlertDelivery>();

    public DbSet<WantedAlert> WantedAlerts => Set<WantedAlert>();

    public DbSet<AlertOutboxMessage> AlertOutbox => Set<AlertOutboxMessage>();

    /// <summary>Active Room Wanted requests (replicated from <c>wanted.events</c>, ADR-0016).</summary>
    public DbSet<WantedRequestRow> WantedRequests => Set<WantedRequestRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);
        // Created by the database init script; declared so the model states what the trigram indexes need.
        modelBuilder.HasPostgresExtension("pg_trgm");
        ConfigureListing(modelBuilder.Entity<IndexedListing>());
        ConfigureState(modelBuilder.Entity<IndexState>());
        modelBuilder.Entity<IndexSetting>(e =>
        {
            e.ToTable("index_setting");
            e.HasKey(x => x.Name).HasName("pk_index_setting");
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Value).HasMaxLength(500);
        });
        ConfigureLocation(modelBuilder);
        modelBuilder.Entity<SearchDailyStatRow>(e =>
        {
            e.ToTable("search_daily_stat", t =>
            {
                t.HasCheckConstraint("ck_search_daily_stat_kind", "kind IN ('total', 'no_result', 'station', 'line', 'area')");
                t.HasCheckConstraint("ck_search_daily_stat_searches", "searches > 0");
                t.HasCheckConstraint("ck_search_daily_stat_place", "(place = '') = (kind IN ('total', 'no_result'))");
            });
            e.HasKey(x => new { x.Day, x.CountryCode, x.Kind, x.Place }).HasName("pk_search_daily_stat");
            e.Property(x => x.CountryCode).HasColumnType("char(2)");
            e.Property(x => x.Kind).HasMaxLength(20);
            e.Property(x => x.Place).HasMaxLength(20);
        });
        modelBuilder.Entity<UserBlockRow>(e =>
        {
            e.ToTable("user_block");
            e.HasKey(x => new { x.UserId, x.BlockedAdvertiserId }).HasName("pk_user_block");
        });
        modelBuilder.Entity<UserBlockState>(e =>
        {
            // Last applied profile event per user; Deleted = the account is gone and nothing may be written for it again.
            e.ToTable("user_block_state", t => t.HasCheckConstraint("ck_user_block_state_version", "last_version >= 0"));
            e.HasKey(x => x.UserId).HasName("pk_user_block_state");
        });
        modelBuilder.Entity<AdvertiserReplica>(e =>
        {
            // 'unknown' with version 0 = created by the listing indexer before any advertiser event arrived.
            e.ToTable("advertiser", t =>
            {
                t.HasCheckConstraint("ck_advertiser_version", "last_version >= 0");
                t.HasCheckConstraint("ck_advertiser_type", "advertiser_type IN ('unknown', 'owner', 'authorised_tenant', 'agent')");
            });
            e.HasKey(x => x.UserId).HasName("pk_advertiser");
            e.Property(x => x.AdvertiserType).HasMaxLength(30);
            e.Property(x => x.VerifiedChannels).HasDefaultValueSql("'{}'::text[]");
        });

        ConfigureAlerts(modelBuilder);

        foreach (var property in modelBuilder.Model.GetEntityTypes().SelectMany(t => t.GetProperties()))
        {
            property.SetColumnName(SnakeCase(property.Name));
        }
    }

    private static void ConfigureAlerts(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SavedListingRow>(e =>
        {
            e.ToTable("saved_listing", AlertSchema);
            e.HasKey(x => new { x.UserId, x.ListingId }).HasName("pk_saved_listing");
            e.HasIndex(x => new { x.UserId, x.SavedAt, x.ListingId }).HasDatabaseName("ix_saved_listing_user_saved");
            e.HasIndex(x => x.ListingId).HasDatabaseName("ix_saved_listing_listing");
        });
        modelBuilder.Entity<SavedSearchRow>(e =>
        {
            e.ToTable("saved_search", AlertSchema, t =>
            {
                t.HasCheckConstraint("ck_saved_search_frequency", "frequency IN ('instant', 'daily')");
                t.HasCheckConstraint("ck_saved_search_name", "char_length(name) BETWEEN 1 AND 200");
            });
            e.HasKey(x => x.Id).HasName("pk_saved_search");
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.Filter).HasColumnType("jsonb");
            e.Property(x => x.CountryCode).HasMaxLength(2).IsFixedLength();
            e.Property(x => x.PriceBasis).HasMaxLength(20);
            e.Property(x => x.PriceMax).HasPrecision(12, 2);
            e.Property(x => x.Frequency).HasMaxLength(10);
            e.HasIndex(x => x.UserId).HasDatabaseName("ix_saved_search_user");
            // The matcher reads searches with alerts on, by country, in ID order.
            e.HasIndex(x => new { x.CountryCode, x.Id }).HasDatabaseName("ix_saved_search_alerts").HasFilter("alerts_enabled");
        });
        modelBuilder.Entity<ListingCandidate>(e =>
        {
            e.ToTable("listing_candidate", AlertSchema);
            e.HasKey(x => x.ListingId).HasName("pk_listing_candidate");
            e.HasIndex(x => x.EnqueuedAt).HasDatabaseName("ix_listing_candidate_enqueued");
        });
        modelBuilder.Entity<WantedCandidate>(e =>
        {
            e.ToTable("wanted_candidate", AlertSchema);
            e.HasKey(x => x.RequestId).HasName("pk_wanted_candidate");
            e.HasIndex(x => x.EnqueuedAt).HasDatabaseName("ix_wanted_candidate_enqueued");
        });
        modelBuilder.Entity<AlertDelivery>(e =>
        {
            e.ToTable("alert_delivery", AlertSchema);
            e.HasKey(x => new { x.SavedSearchId, x.ListingId }).HasName("pk_alert_delivery");
            e.HasIndex(x => x.UserId).HasDatabaseName("ix_alert_delivery_user");
        });
        modelBuilder.Entity<WantedAlert>(e =>
        {
            e.ToTable("wanted_alert", AlertSchema);
            e.HasKey(x => new { x.RequestId, x.AdvertiserId }).HasName("pk_wanted_alert");
            e.HasIndex(x => x.AdvertiserId).HasDatabaseName("ix_wanted_alert_advertiser");
        });
        modelBuilder.Entity<AlertOutboxMessage>(e =>
        {
            e.ToTable("outbox", AlertSchema, t => t.HasCheckConstraint("ck_alert_outbox_priority", "priority IN ('normal', 'visibility')"));
            e.HasKey(x => x.Id).HasName("pk_alert_outbox");
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.EventType).HasMaxLength(80);
            e.Property(x => x.Priority).HasMaxLength(20);
            e.Property(x => x.Payload).HasColumnType("jsonb");
            e.Property(x => x.Attempts).HasDefaultValue(0);
            e.HasIndex(x => x.OccurredAt).HasDatabaseName("ix_alert_outbox_unpublished").HasFilter("published_at IS NULL");
        });
        modelBuilder.Entity<WantedRequestRow>(e =>
        {
            e.ToTable("wanted_request", t =>
            {
                t.HasCheckConstraint("ck_wanted_request_version", "last_version >= 0");
                t.HasCheckConstraint("ck_wanted_request_active", "NOT active OR (filter IS NOT NULL AND published_at IS NOT NULL AND expires_at IS NOT NULL)");
            });
            e.HasKey(x => x.RequestId).HasName("pk_wanted_request");
            e.Property(x => x.RequestId).ValueGeneratedNever();
            e.Property(x => x.CountryCode).HasMaxLength(2).IsFixedLength();
            e.Property(x => x.Filter).HasColumnType("jsonb");
            e.Property(x => x.PriceBasis).HasMaxLength(20);
            e.Property(x => x.PriceMax).HasPrecision(12, 2);
            e.HasIndex(x => x.OwnerId).HasDatabaseName("ix_wanted_request_owner");
            e.HasIndex(x => new { x.CountryCode, x.PublishedAt }).HasDatabaseName("ix_wanted_request_active").HasFilter("active");
        });
    }

    private static void ConfigureListing(EntityTypeBuilder<IndexedListing> e)
    {
        e.ToTable("room_listing_index", t =>
        {
            t.HasCheckConstraint("ck_rli_price_basis", "price_basis IN ('per_person', 'per_bed', 'per_room', 'per_property')");
            t.HasCheckConstraint("ck_rli_deposit_status", "deposit_status IN ('unknown', 'required', 'none')");
            t.HasCheckConstraint("ck_rli_agent_fee_status", "agent_fee_status IN ('unknown', 'required', 'none')");
            t.HasCheckConstraint("ck_rli_utilities_status", "utilities_status IN ('unknown', 'included', 'separate')");
            t.HasCheckConstraint("ck_rli_cooking_policy", "cooking_policy IN ('unknown', 'full', 'light', 'none')");
            t.HasCheckConstraint("ck_rli_house_rules", "smoking_policy IN ('unknown', 'allowed', 'restricted', 'not_allowed') AND visitor_policy IN ('unknown', 'allowed', 'restricted', 'not_allowed') AND pet_policy IN ('unknown', 'allowed', 'restricted', 'not_allowed')");
            t.HasCheckConstraint("ck_rli_owner_staying", "owner_staying IN ('unknown', 'yes', 'no')");
            t.HasCheckConstraint("ck_rli_for_gender", "for_gender IN ('unknown', 'male', 'female', 'both')");
            t.HasCheckConstraint("ck_rli_couples", "couples IN ('unknown', 'yes', 'no')");
            t.HasCheckConstraint("ck_rli_estimate", "cost_estimate_complete = (est_move_in_total IS NOT NULL)");
        });
        e.HasKey(x => x.ListingId).HasName("pk_room_listing_index");
        e.Property(x => x.ListingId).ValueGeneratedNever();
        e.Property(x => x.CountryCode).HasColumnType("char(2)");
        e.Property(x => x.Currency).HasColumnType("char(3)");
        e.Property(x => x.Location).HasColumnType("geography(Point,4326)");
        e.Property(x => x.PostalCode).HasMaxLength(20);
        foreach (var name in new[] { nameof(IndexedListing.PropertyType), nameof(IndexedListing.FlatType), nameof(IndexedListing.Arrangement), nameof(IndexedListing.PriceBasis), nameof(IndexedListing.PricePeriod), nameof(IndexedListing.DepositStatus), nameof(IndexedListing.AgentFeeStatus), nameof(IndexedListing.UtilitiesStatus), nameof(IndexedListing.CookingPolicy), nameof(IndexedListing.SmokingPolicy), nameof(IndexedListing.VisitorPolicy), nameof(IndexedListing.PetPolicy), nameof(IndexedListing.OwnerStaying), nameof(IndexedListing.AdvertiserType) })
        {
            e.Property(name).HasMaxLength(30);
        }

        foreach (var name in new[] { nameof(IndexedListing.PriceAmount), nameof(IndexedListing.DepositAmount), nameof(IndexedListing.AgentFeeAmount), nameof(IndexedListing.EstMonthlyTotal), nameof(IndexedListing.EstMoveInTotal) })
        {
            e.Property(name).HasPrecision(12, 2);
        }

        e.Property(x => x.TitleMy).HasMaxLength(200);
        e.Property(x => x.TitleEn).HasMaxLength(200);
        e.Property(x => x.SearchTextEn).HasComputedColumnSql("to_tsvector('english'::regconfig, coalesce(title_en, ''))", stored: true);
        e.Property(x => x.SearchTextTrgm).HasComputedColumnSql("lower(coalesce(title_my, '') || ' ' || coalesce(title_en, ''))", stored: true);

        e.HasIndex(x => x.Location).HasDatabaseName("ix_rli_location").HasMethod("gist");
        e.HasIndex(x => new { x.CountryCode, x.PriceBasis, x.PriceAmount, x.ListingId }).HasDatabaseName("ix_rli_price");
        e.HasIndex(x => new { x.CountryCode, x.ListedAt, x.ListingId }).HasDatabaseName("ix_rli_listed").IsDescending(false, true, false);
        e.HasIndex(x => x.AvailableFrom).HasDatabaseName("ix_rli_available");
        e.HasIndex(x => x.ExpiresAt).HasDatabaseName("ix_rli_expires");
        e.HasIndex(x => x.AreaId).HasDatabaseName("ix_rli_area_id");
        e.HasIndex(x => new { x.CountryCode, x.PostalCode }).HasDatabaseName("ix_rli_postal_code");
        e.Property(x => x.PhotoIds).HasDefaultValueSql("'{}'::uuid[]");
        e.Property(x => x.ForGender).HasMaxLength(30).HasDefaultValue("unknown");
        e.Property(x => x.Couples).HasMaxLength(10).HasDefaultValue("unknown");
        e.Property(x => x.ContactChannels).HasDefaultValueSql("'{}'::text[]");
        e.HasIndex(x => x.AmenityIds).HasDatabaseName("ix_rli_amenities").HasMethod("gin");
        e.HasIndex(x => x.RoomTypes).HasDatabaseName("ix_rli_room_types").HasMethod("gin");
        e.HasIndex(x => x.SearchTextTrgm).HasDatabaseName("ix_rli_trgm").HasMethod("gin").HasOperators("gin_trgm_ops");
        e.HasIndex(x => x.SearchTextEn).HasDatabaseName("ix_rli_fts").HasMethod("gin");
    }

    private static void ConfigureState(EntityTypeBuilder<IndexState> e)
    {
        e.ToTable("index_state");
        e.HasKey(x => x.ListingId).HasName("pk_index_state");
        e.Property(x => x.ListingId).ValueGeneratedNever();
    }

    /// <summary>
    /// Location master data replicated from <c>location.events</c> (Phase 08, MRT_SEARCH_DESIGN.md §2–§3). No foreign
    /// keys: events arrive in any order, and a listing or station may reference a record that is still on its way.
    /// </summary>
    private static void ConfigureLocation(ModelBuilder modelBuilder)
    {
        var area = modelBuilder.Entity<SearchArea>();
        area.ToTable("area", t => t.HasCheckConstraint("ck_area_type", "type IN ('region', 'planning_area', 'district')"));
        area.HasKey(x => x.AreaId).HasName("pk_area");
        area.Property(x => x.AreaId).ValueGeneratedNever();
        area.Property(x => x.CountryCode).HasColumnType("char(2)");
        area.Property(x => x.Key).HasMaxLength(40);
        area.Property(x => x.Type).HasMaxLength(20);
        area.Property(x => x.NameEn).HasMaxLength(120);
        area.Property(x => x.NameMy).HasMaxLength(120);
        area.HasIndex(x => x.ParentId).HasDatabaseName("ix_area_parent_id");

        var line = modelBuilder.Entity<SearchTransitLine>();
        line.ToTable("transit_line", t =>
        {
            t.HasCheckConstraint("ck_transit_line_transport_type", "transport_type IN ('mrt', 'lrt')");
            t.HasCheckConstraint("ck_transit_line_colour", "colour ~ '^#[0-9A-F]{6}$'");
        });
        line.HasKey(x => new { x.CountryCode, x.Code }).HasName("pk_transit_line");
        line.Property(x => x.CountryCode).HasColumnType("char(2)");
        line.Property(x => x.Code).HasMaxLength(4);
        line.Property(x => x.TransportType).HasMaxLength(10);
        line.Property(x => x.Colour).HasColumnType("char(7)");
        line.Property(x => x.NameEn).HasMaxLength(120);
        line.Property(x => x.NameMy).HasMaxLength(120);

        var station = modelBuilder.Entity<SearchTransitStation>();
        station.ToTable("transit_station", t => t.HasCheckConstraint("ck_transit_station_dates", "closed_on IS NULL OR closed_on > opened_on"));
        station.HasKey(x => x.StationId).HasName("pk_transit_station");
        station.Property(x => x.StationId).ValueGeneratedNever();
        station.Property(x => x.CountryCode).HasColumnType("char(2)");
        station.Property(x => x.Key).HasMaxLength(40);
        station.Property(x => x.NameEn).HasMaxLength(120);
        station.Property(x => x.NameMy).HasMaxLength(120);
        station.Property(x => x.Location).HasColumnType("geography(Point,4326)");
        station.HasIndex(x => x.Location).HasMethod("gist").HasDatabaseName("ix_transit_station_location");
        station.HasIndex(x => x.CountryCode).HasDatabaseName("ix_transit_station_country_code");

        var membership = modelBuilder.Entity<SearchStationLine>();
        membership.ToTable("transit_station_line", t => t.HasCheckConstraint("ck_transit_station_line_sequence", "sequence >= 1"));
        membership.HasKey(x => new { x.StationId, x.LineCode }).HasName("pk_transit_station_line");
        membership.Property(x => x.LineCode).HasMaxLength(4);
        membership.Property(x => x.StationCode).HasMaxLength(5);
        membership.HasIndex(x => x.LineCode).HasDatabaseName("ix_transit_station_line_line_code");

        var postal = modelBuilder.Entity<SearchPostalPoint>();
        postal.ToTable("postal_point");
        postal.HasKey(x => new { x.CountryCode, x.PostalCode }).HasName("pk_postal_point");
        postal.Property(x => x.CountryCode).HasColumnType("char(2)");
        postal.Property(x => x.PostalCode).HasMaxLength(12);
        postal.Property(x => x.Location).HasColumnType("geography(Point,4326)");

        // MRT_SEARCH_DESIGN.md §3: (station, distance, listing) makes "listings within d of station s" an index range scan.
        var distance = modelBuilder.Entity<ListingStationDistance>();
        distance.ToTable("listing_station_distance", t => t.HasCheckConstraint("ck_listing_station_distance_m", "distance_m >= 0"));
        distance.HasKey(x => new { x.StationId, x.DistanceM, x.ListingId }).HasName("pk_listing_station_distance");
        // Ordered per listing: the nearest-station LATERAL reads it in distance order and stops at LIMIT 1.
        distance.HasIndex(x => new { x.ListingId, x.DistanceM, x.StationId }).HasDatabaseName("ix_listing_station_distance_listing");
    }

    private static string SnakeCase(string name)
    {
        var builder = new StringBuilder(name.Length + 8);
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (char.IsUpper(c))
            {
                if (i > 0)
                {
                    builder.Append('_');
                }

                builder.Append(char.ToLowerInvariant(c));
            }
            else
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }
}

/// <summary>A row of <c>search.room_listing_index</c>. Written only by the indexer.</summary>
public sealed class IndexedListing
{
    public Guid ListingId { get; set; }
    public long AggregateVersion { get; set; }
    public Guid AdvertiserId { get; set; }
    public string CountryCode { get; set; } = string.Empty;
    public string Currency { get; set; } = string.Empty;
    public Point Location { get; set; } = null!;
    public string PostalCode { get; set; } = string.Empty;
    public int? AreaId { get; set; }
    public string PropertyType { get; set; } = string.Empty;
    public string FlatType { get; set; } = string.Empty;
    public string[] RoomTypes { get; set; } = [];
    public string Arrangement { get; set; } = string.Empty;
    public string[] BathroomTypes { get; set; } = [];
    public string[] Furnishings { get; set; } = [];
    public string[] BedTypes { get; set; } = [];
    public decimal PriceAmount { get; set; }
    public string PriceBasis { get; set; } = string.Empty;
    public string PricePeriod { get; set; } = string.Empty;
    public string DepositStatus { get; set; } = string.Empty;
    public decimal? DepositAmount { get; set; }
    public bool DepositAmountDerived { get; set; }
    public string AgentFeeStatus { get; set; } = string.Empty;
    public decimal? AgentFeeAmount { get; set; }
    public string UtilitiesStatus { get; set; } = string.Empty;
    public decimal? EstMonthlyTotal { get; set; }
    public decimal? EstMoveInTotal { get; set; }
    public bool CostEstimateComplete { get; set; }
    public short? MaxOccupancy { get; set; }
    public short? CurrentOccupants { get; set; }
    public short? AvailableSpaces { get; set; }
    public string CookingPolicy { get; set; } = string.Empty;
    public string SmokingPolicy { get; set; } = string.Empty;
    public string VisitorPolicy { get; set; } = string.Empty;
    public string PetPolicy { get; set; } = string.Empty;
    public string OwnerStaying { get; set; } = string.Empty;

    /// <summary><c>unknown</c> in rows written before the column existed, until they are indexed again.</summary>
    public string ForGender { get; set; } = "unknown";
    public string Couples { get; set; } = "unknown";
    public DateOnly AvailableFrom { get; set; }
    public short? MinLeaseMonths { get; set; }
    public short? MaxLeaseMonths { get; set; }
    public int[] AmenityIds { get; set; } = [];
    public string AdvertiserType { get; set; } = string.Empty;
    public bool ContactVerified { get; set; }
    public bool IdentityVerified { get; set; }
    public short PhotoCount { get; set; }
    public Guid? CoverPhotoId { get; set; }

    /// <summary>All photos in display order, the cover first. Empty in rows written before the column existed, until they are indexed again.</summary>
    public Guid[] PhotoIds { get; set; } = [];
    public string[] ContactChannels { get; set; } = [];

    public double CompletenessScore { get; set; }
    public DateTimeOffset PublishedAt { get; set; }
    public DateTimeOffset ListedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? AvailabilityConfirmedAt { get; set; }
    public DateTimeOffset? RepostedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public string? TitleMy { get; set; }
    public string? TitleEn { get; set; }
    public NpgsqlTsVector? SearchTextEn { get; set; }
    public string? SearchTextTrgm { get; set; }
    public DateTimeOffset IndexedAt { get; set; }
}

/// <summary>Last applied aggregate version per listing, kept after deletion (DATABASE_DESIGN.md §4 design note).</summary>
public sealed class SearchArea
{
    public int AreaId { get; set; }

    public string CountryCode { get; set; } = string.Empty;

    public string Key { get; set; } = string.Empty;

    public string Type { get; set; } = string.Empty;

    public int? ParentId { get; set; }

    public string NameEn { get; set; } = string.Empty;

    public string? NameMy { get; set; }

    public long LastVersion { get; set; }
}

public sealed class SearchDailyStatRow
{
    public DateOnly Day { get; set; }

    public string CountryCode { get; set; } = string.Empty;

    public string Kind { get; set; } = string.Empty;

    public string Place { get; set; } = string.Empty;

    public int Searches { get; set; }
}

public sealed class SearchTransitLine
{
    public string CountryCode { get; set; } = string.Empty;

    public string Code { get; set; } = string.Empty;

    public int LineId { get; set; }

    public string TransportType { get; set; } = string.Empty;

    public string Colour { get; set; } = string.Empty;

    public string NameEn { get; set; } = string.Empty;

    public string? NameMy { get; set; }

    public int SortOrder { get; set; }

    public long LastVersion { get; set; }
}

public sealed class SearchTransitStation
{
    public int StationId { get; set; }

    public string CountryCode { get; set; } = string.Empty;

    public string Key { get; set; } = string.Empty;

    public string NameEn { get; set; } = string.Empty;

    public string? NameMy { get; set; }

    public Point Location { get; set; } = null!;

    public DateOnly OpenedOn { get; set; }

    public DateOnly? ClosedOn { get; set; }

    public long LastVersion { get; set; }
}

public sealed class SearchStationLine
{
    public int StationId { get; set; }

    public string LineCode { get; set; } = string.Empty;

    public string StationCode { get; set; } = string.Empty;

    public int Sequence { get; set; }
}

public sealed class SearchPostalPoint
{
    public string CountryCode { get; set; } = string.Empty;

    public string PostalCode { get; set; } = string.Empty;

    public Point Location { get; set; } = null!;

    public int? AreaId { get; set; }

    public long LastVersion { get; set; }
}

public sealed class ListingStationDistance
{
    public int StationId { get; set; }

    /// <summary>Straight-line distance, rounded to metres (MRT_SEARCH_DESIGN.md §2).</summary>
    public int DistanceM { get; set; }

    public Guid ListingId { get; set; }
}

/// <summary>
/// A value the indexer built the read model with, so other processes can check it (K-41): for example
/// <c>station_distance_meters</c>, the precompute radius of <c>listing_station_distance</c>.
/// </summary>
public sealed class IndexSetting
{
    public string Name { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class UserBlockRow
{
    public Guid UserId { get; set; }
    public Guid BlockedAdvertiserId { get; set; }
}

public sealed class UserBlockState
{
    public Guid UserId { get; set; }
    public long LastVersion { get; set; }
    public bool Deleted { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class AdvertiserReplica
{
    public Guid UserId { get; set; }
    public string AdvertiserType { get; set; } = string.Empty;
    public bool ContactVerified { get; set; }
    public string[] VerifiedChannels { get; set; } = [];
    public long LastVersion { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class IndexState
{
    public Guid ListingId { get; set; }
    public long LastVersion { get; set; }
    public bool Deleted { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
