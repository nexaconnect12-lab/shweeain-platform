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

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);
        // Created by the database init script; declared so the model states what the trigram indexes need.
        modelBuilder.HasPostgresExtension("pg_trgm");
        ConfigureListing(modelBuilder.Entity<IndexedListing>());
        ConfigureState(modelBuilder.Entity<IndexState>());

        foreach (var property in modelBuilder.Model.GetEntityTypes().SelectMany(t => t.GetProperties()))
        {
            property.SetColumnName(SnakeCase(property.Name));
        }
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
    public DateOnly AvailableFrom { get; set; }
    public short? MinLeaseMonths { get; set; }
    public short? MaxLeaseMonths { get; set; }
    public int[] AmenityIds { get; set; } = [];
    public string AdvertiserType { get; set; } = string.Empty;
    public bool ContactVerified { get; set; }
    public bool IdentityVerified { get; set; }
    public short PhotoCount { get; set; }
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
public sealed class IndexState
{
    public Guid ListingId { get; set; }
    public long LastVersion { get; set; }
    public bool Deleted { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
