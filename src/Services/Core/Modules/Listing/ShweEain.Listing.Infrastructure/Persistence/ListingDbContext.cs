using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using NetTopologySuite.Geometries;
using ShweEain.BuildingBlocks.Infrastructure.Persistence;
using ShweEain.Listing.Application;
using ShweEain.Listing.Domain;
using ListingAggregate = ShweEain.Listing.Domain.Listing;

namespace ShweEain.Listing.Infrastructure.Persistence;

/// <summary>
/// EF Core model of schema <c>listing</c> (DATABASE_DESIGN.md §3). Conventions from DATABASE_DESIGN.md §1: snake_case
/// names, enums as text with a CHECK constraint, unknown as NULL, a <c>version</c> concurrency column on aggregate
/// roots, no foreign keys to other schemas. Deviation (recorded in DATABASE_DESIGN.md): an offer's rooms and amenities
/// are <c>uuid[]</c>/<c>int[]</c> columns of <c>rental_offer</c> instead of link tables.
/// </summary>
public sealed class ListingDbContext(DbContextOptions<ListingDbContext> options) : DbContext(options)
{
    public const string Schema = "listing";
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    /// <summary>INV-02: at most one live listing per offer.</summary>
    public const string LiveOfferIndex = "ux_listing_live_offer_key";

    /// <summary>Ad numbers start here, so that they all have six digits or more.</summary>
    internal const long FirstNumber = 100_001;

    internal const string LiveStatesSql = "state IN ('pending_review', 'active', 'paused')";

    private static readonly ValueConverter<GeoPoint, Point> PointConverter = new(
        v => new Point(v.Longitude, v.Latitude) { SRID = 4326 },
        p => GeoPoint.Create(p.Y, p.X));

    public DbSet<Property> Properties => Set<Property>();

    public DbSet<ListingAggregate> Listings => Set<ListingAggregate>();

    public DbSet<RentalOffer> Offers => Set<RentalOffer>();

    public DbSet<OutboxMessage> Outbox => Set<OutboxMessage>();

    public DbSet<ListingDraft> Drafts => Set<ListingDraft>();

    public DbSet<ListingHistoryEntry> History => Set<ListingHistoryEntry>();

    internal const string HistorySequence = "Sequence";

    internal DbSet<ListingDailyStatRow> DailyStats => Set<ListingDailyStatRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);
        ConfigureProperty(modelBuilder.Entity<Property>());
        ConfigureRoom(modelBuilder.Entity<Room>());
        ConfigureListing(modelBuilder.Entity<ListingAggregate>());
        ConfigureOffer(modelBuilder.Entity<RentalOffer>());
        ConfigurePublication(modelBuilder.Entity<ListingPublication>());
        ConfigureRepost(modelBuilder.Entity<ListingRepost>());
        ConfigureOutbox(modelBuilder.Entity<OutboxMessage>());
        ConfigureDraft(modelBuilder.Entity<ListingDraft>());
        ConfigureHistory(modelBuilder.Entity<ListingHistoryEntry>());
        ConfigureDailyStat(modelBuilder.Entity<ListingDailyStatRow>());
    }

    private static void Aggregate<T>(EntityTypeBuilder<T> e)
        where T : AggregateRoot
    {
        e.Property(x => x.Version).HasColumnName("version").IsConcurrencyToken();
        e.Property(x => x.CreatedAt).HasColumnName("created_at");
        e.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        e.Ignore(x => x.DomainEvents);
        e.Ignore(x => x.HasUncommittedChange);
    }

    private static void Enum<TEntity, TEnum>(EntityTypeBuilder<TEntity> e, System.Linq.Expressions.Expression<Func<TEntity, TEnum>> property, string column, int maxLength = 30)
        where TEntity : class
        where TEnum : struct, System.Enum =>
        e.Property(property).HasColumnName(column).HasMaxLength(maxLength).HasConversion(EnumText.Converter<TEnum>());

    private static void ConfigureProperty(EntityTypeBuilder<Property> e)
    {
        e.ToTable("property", t =>
        {
            t.HasCheckConstraint("ck_property_property_type", EnumText.CheckSql<PropertyType>("property_type"));
            t.HasCheckConstraint("ck_property_flat_type", EnumText.CheckSql<FlatType>("flat_type"));
            t.HasCheckConstraint("ck_property_owner_staying", EnumText.CheckSql<YesNoUnknown>("owner_staying"));
            t.HasCheckConstraint("ck_property_flat_type_hdb", "(property_type = 'hdb') = (flat_type <> 'not_applicable')");
            t.HasCheckConstraint("ck_property_floor_area", "floor_area_sqm IS NULL OR floor_area_sqm > 0");
            t.HasCheckConstraint("ck_property_other_occupants", "other_occupants IS NULL OR other_occupants BETWEEN 0 AND 50");
            t.HasCheckConstraint("ck_property_country", "country_code ~ '^[A-Z]{2}$'");
        });
        e.HasKey(x => x.Id).HasName("pk_property");
        e.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        e.Property(x => x.AdvertiserId).HasColumnName("advertiser_id");
        e.Property(x => x.CountryCode).HasColumnName("country_code").HasColumnType("char(2)");
        Enum(e, x => x.PropertyType, "property_type");
        Enum(e, x => x.FlatType, "flat_type");
        Enum(e, x => x.OwnerStaying, "owner_staying", 10);
        e.Ignore(x => x.FloorAreaSqm);
        e.Ignore(x => x.OtherOccupants);
        e.Property(x => x.FloorAreaSqmValue).HasColumnName("floor_area_sqm").HasPrecision(9, 2);
        e.Property(x => x.OtherOccupantsValue).HasColumnName("other_occupants");
        e.ComplexProperty(x => x.Address, a =>
        {
            a.Property(x => x.PostalCode).HasColumnName("postal_code").HasMaxLength(12);
            a.Property(x => x.Block).HasColumnName("block").HasMaxLength(PropertyAddress.MaxPartLength);
            a.Property(x => x.Street).HasColumnName("street").HasMaxLength(PropertyAddress.MaxPartLength);
            a.Property(x => x.Building).HasColumnName("building").HasMaxLength(PropertyAddress.MaxPartLength);
        });
        e.Property(x => x.UnitNumberProtected).HasColumnName("unit_number_enc");
        e.Property(x => x.PublicPoint).HasColumnName("public_point").HasColumnType("geography(Point,4326)").HasConversion(PointConverter);
        Aggregate(e);
        e.HasMany(x => x.Rooms).WithOne().HasForeignKey(x => x.PropertyId).HasConstraintName("fk_room_property").OnDelete(DeleteBehavior.Cascade);
        e.Navigation(x => x.Rooms).UsePropertyAccessMode(PropertyAccessMode.Field).AutoInclude();
        e.HasIndex(x => x.AdvertiserId).HasDatabaseName("ix_property_advertiser_id");
    }

    private static void ConfigureRoom(EntityTypeBuilder<Room> e)
    {
        e.ToTable("room", t =>
        {
            t.HasCheckConstraint("ck_room_room_type", EnumText.CheckSql<RoomType>("room_type"));
            t.HasCheckConstraint("ck_room_bathroom_type", EnumText.CheckSql<BathroomType>("bathroom_type"));
            t.HasCheckConstraint("ck_room_bed_type", EnumText.CheckSql<BedType>("bed_type"));
            t.HasCheckConstraint("ck_room_furnishing", EnumText.CheckSql<Furnishing>("furnishing"));
            t.HasCheckConstraint("ck_room_max_occupancy", "max_occupancy IS NULL OR max_occupancy BETWEEN 1 AND 50");
        });
        e.HasKey(x => x.Id).HasName("pk_room");
        e.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        e.Property(x => x.PropertyId).HasColumnName("property_id");
        Enum(e, x => x.RoomType, "room_type");
        Enum(e, x => x.BathroomType, "bathroom_type");
        Enum(e, x => x.BedType, "bed_type");
        Enum(e, x => x.Furnishing, "furnishing");
        e.Ignore(x => x.MaxOccupancy);
        e.Property(x => x.MaxOccupancyValue).HasColumnName("max_occupancy");
        e.HasIndex(x => x.PropertyId).HasDatabaseName("ix_room_property_id");
    }

    private static void ConfigureListing(EntityTypeBuilder<ListingAggregate> e)
    {
        e.ToTable("listing", t =>
        {
            t.HasCheckConstraint("ck_listing_state", EnumText.CheckSql<ListingState>("state"));
            t.HasCheckConstraint("ck_listing_offer_key", "offer_key ~ '^[0-9a-f]{64}$'");
            t.HasCheckConstraint("ck_listing_country", "country_code ~ '^[A-Z]{2}$'");
            t.HasCheckConstraint("ck_listing_repost_count", "repost_count >= 0");
            t.HasCheckConstraint("ck_listing_active_dates", "state NOT IN ('active', 'paused') OR (published_at IS NOT NULL AND expires_at IS NOT NULL)");
        });
        e.HasKey(x => x.Id).HasName("pk_listing");
        e.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        e.Property(x => x.Number).HasColumnName("number").UseIdentityAlwaysColumn().HasIdentityOptions(startValue: FirstNumber);
        e.HasIndex(x => x.Number).HasDatabaseName("ux_listing_number").IsUnique();
        e.Property(x => x.PropertyId).HasColumnName("property_id");
        e.Property(x => x.AdvertiserId).HasColumnName("advertiser_id");
        e.Property(x => x.CountryCode).HasColumnName("country_code").HasColumnType("char(2)");
        e.Property(x => x.OfferKey).HasColumnName("offer_key").HasColumnType("char(64)");
        Enum(e, x => x.State, "state");
        e.Ignore(x => x.Title);
        e.Ignore(x => x.Description);
        e.Ignore(x => x.IsLive);
        e.Property(x => x.TitleMy).HasColumnName("title_my").HasMaxLength(ListingAggregate.MaxTitleLength);
        e.Property(x => x.TitleEn).HasColumnName("title_en").HasMaxLength(ListingAggregate.MaxTitleLength);
        e.Property(x => x.DescriptionMy).HasColumnName("description_my").HasMaxLength(ListingAggregate.MaxDescriptionLength);
        e.Property(x => x.DescriptionEn).HasColumnName("description_en").HasMaxLength(ListingAggregate.MaxDescriptionLength);
        e.PrimitiveCollection(x => x.ContactChannels).HasField("_contactChannels").UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName("contact_channels").ElementType(t => t.HasConversion(EnumText.Converter<ContactChannel>()));
        e.PrimitiveCollection(x => x.ReviewFlags).HasField("_reviewFlags").UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName("review_flags").ElementType(t => t.HasConversion(EnumText.Converter<ReviewReason>()));
        e.PrimitiveCollection(x => x.PhotoIds).HasField("_photoIds").UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName("photo_ids").HasDefaultValueSql("'{}'::uuid[]");
        e.Property(x => x.PublishedAt).HasColumnName("published_at");
        e.Property(x => x.ExpiresAt).HasColumnName("expires_at");
        e.Property(x => x.RepostedAt).HasColumnName("reposted_at");
        e.Property(x => x.RepostCount).HasColumnName("repost_count");
        e.Property(x => x.AvailabilityConfirmedAt).HasColumnName("availability_confirmed_at");
        e.Property(x => x.RemovalReason).HasColumnName("removal_reason").HasMaxLength(60);
        e.Property(x => x.DeletedAt).HasColumnName("deleted_at");
        e.Property(x => x.OwnerDeletedAt).HasColumnName("owner_deleted_at");
        e.Property(x => x.ExpiryReminderAt).HasColumnName("expiry_reminder_at");
        e.Property(x => x.AvailabilityAskedAt).HasColumnName("availability_asked_at");
        e.Ignore(x => x.PausedWithoutAnswer);
        Aggregate(e);

        e.HasOne<Property>().WithMany().HasForeignKey(x => x.PropertyId).HasConstraintName("fk_listing_property").OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.Offer).WithOne().HasForeignKey<RentalOffer>(x => x.ListingId).HasConstraintName("fk_rental_offer_listing").OnDelete(DeleteBehavior.Cascade);
        e.Navigation(x => x.Offer).IsRequired().AutoInclude();
        e.HasMany(x => x.Publications).WithOne().HasForeignKey(x => x.ListingId).HasConstraintName("fk_listing_publication_listing").OnDelete(DeleteBehavior.Restrict);
        e.Navigation(x => x.Publications).UsePropertyAccessMode(PropertyAccessMode.Field);
        e.HasMany(x => x.Reposts).WithOne().HasForeignKey(x => x.ListingId).HasConstraintName("fk_listing_repost_listing").OnDelete(DeleteBehavior.Restrict);
        e.Navigation(x => x.Reposts).UsePropertyAccessMode(PropertyAccessMode.Field);
        e.HasMany(x => x.History).WithOne().HasForeignKey(x => x.ListingId).HasConstraintName("fk_listing_history_listing").OnDelete(DeleteBehavior.Restrict);
        e.Navigation(x => x.History).UsePropertyAccessMode(PropertyAccessMode.Field);

        e.HasIndex(x => x.OfferKey).HasDatabaseName(LiveOfferIndex).IsUnique().HasFilter(LiveStatesSql);
        e.HasIndex(x => x.PropertyId).HasDatabaseName("ix_listing_property_id");
        e.HasIndex(x => new { x.AdvertiserId, x.State }).HasDatabaseName("ix_listing_advertiser_id_state");
        e.HasIndex(x => x.ExpiresAt).HasDatabaseName("ix_listing_expires_at_live").HasFilter("state IN ('active', 'paused')");
        e.HasIndex(x => x.PhotoIds).HasDatabaseName("ix_listing_photo_ids").HasMethod("gin");
    }

    private static void ConfigureOffer(EntityTypeBuilder<RentalOffer> e)
    {
        e.ToTable("rental_offer", t =>
        {
            t.HasCheckConstraint("ck_rental_offer_arrangement", EnumText.CheckSql<Arrangement>("arrangement"));
            t.HasCheckConstraint("ck_rental_offer_price_basis", EnumText.CheckSql<PriceBasis>("price_basis"));
            t.HasCheckConstraint("ck_rental_offer_price_period", EnumText.CheckSql<PricePeriod>("price_period"));
            t.HasCheckConstraint("ck_rental_offer_price", "price_amount > 0");
            t.HasCheckConstraint("ck_rental_offer_currency", "currency ~ '^[A-Z]{3}$'");
            t.HasCheckConstraint("ck_rental_offer_basis_arrangement", "(price_basis <> 'per_bed' OR arrangement = 'bed_space') AND (price_basis <> 'per_property' OR arrangement = 'entire_property')");
            t.HasCheckConstraint("ck_rental_offer_deposit_status", EnumText.CheckSql<TermsStatus>("deposit_status"));
            t.HasCheckConstraint("ck_rental_offer_deposit", "(deposit_status = 'required') = (deposit_amount IS NOT NULL OR deposit_months IS NOT NULL)");
            t.HasCheckConstraint("ck_rental_offer_agent_fee_status", EnumText.CheckSql<TermsStatus>("agent_fee_status"));
            t.HasCheckConstraint("ck_rental_offer_agent_fee", "(agent_fee_status = 'required') = (agent_fee_amount IS NOT NULL)");
            t.HasCheckConstraint("ck_rental_offer_utilities_status", EnumText.CheckSql<UtilitiesStatus>("utilities_status"));
            t.HasCheckConstraint("ck_rental_offer_utilities", "utilities_status = 'separate' OR utilities_amount IS NULL");
            t.HasCheckConstraint("ck_rental_offer_occupancy", "(max_occupancy IS NULL OR max_occupancy >= 1) AND (current_occupants IS NULL OR current_occupants >= 0) AND (max_occupancy IS NULL OR current_occupants IS NULL OR current_occupants <= max_occupancy)");
            t.HasCheckConstraint("ck_rental_offer_lease", "(min_lease_months IS NULL OR min_lease_months >= 1) AND (max_lease_months IS NULL OR max_lease_months >= 1) AND (min_lease_months IS NULL OR max_lease_months IS NULL OR min_lease_months <= max_lease_months)");
            t.HasCheckConstraint("ck_rental_offer_cooking", EnumText.CheckSql<CookingPolicy>("cooking_policy"));
            t.HasCheckConstraint("ck_rental_offer_smoking", EnumText.CheckSql<HouseRulePolicy>("smoking_policy"));
            t.HasCheckConstraint("ck_rental_offer_visitors", EnumText.CheckSql<HouseRulePolicy>("visitor_policy"));
            t.HasCheckConstraint("ck_rental_offer_pets", EnumText.CheckSql<HouseRulePolicy>("pet_policy"));
            t.HasCheckConstraint("ck_rental_offer_for_gender", EnumText.CheckSql<OfferGender>("for_gender"));
            t.HasCheckConstraint("ck_rental_offer_couples", EnumText.CheckSql<YesNoUnknown>("couples"));
            t.HasCheckConstraint("ck_rental_offer_aircon", EnumText.CheckSql<AirconUse>("aircon"));
            t.HasCheckConstraint("ck_rental_offer_floor_level", EnumText.CheckSql<FloorLevel>("floor_level"));
            t.HasCheckConstraint("ck_rental_offer_rooms", "cardinality(room_ids) >= 1");
        });
        e.HasKey(x => x.ListingId).HasName("pk_rental_offer");
        e.Property(x => x.ListingId).HasColumnName("listing_id").ValueGeneratedNever();
        Enum(e, x => x.Arrangement, "arrangement");
        e.PrimitiveCollection(x => x.RoomIds).HasField("_roomIds").UsePropertyAccessMode(PropertyAccessMode.Field).HasColumnName("room_ids");
        e.PrimitiveCollection(x => x.AmenityIds).HasField("_amenityIds").UsePropertyAccessMode(PropertyAccessMode.Field).HasColumnName("amenity_ids");
        foreach (var ignored in new[] { nameof(RentalOffer.Price), nameof(RentalOffer.Deposit), nameof(RentalOffer.AgentFee), nameof(RentalOffer.Utilities), nameof(RentalOffer.Occupancy), nameof(RentalOffer.Lease), nameof(RentalOffer.Rules) })
        {
            e.Ignore(ignored);
        }

        e.Property(x => x.PriceAmount).HasColumnName("price_amount").HasPrecision(12, 2);
        e.Property(x => x.Currency).HasColumnName("currency").HasColumnType("char(3)");
        Enum(e, x => x.PriceBasis, "price_basis");
        Enum(e, x => x.PricePeriod, "price_period");
        Enum(e, x => x.DepositStatus, "deposit_status");
        e.Property(x => x.DepositAmount).HasColumnName("deposit_amount").HasPrecision(12, 2);
        e.Property(x => x.DepositMonths).HasColumnName("deposit_months").HasPrecision(4, 1);
        Enum(e, x => x.AgentFeeStatus, "agent_fee_status");
        e.Property(x => x.AgentFeeAmount).HasColumnName("agent_fee_amount").HasPrecision(12, 2);
        Enum(e, x => x.UtilitiesStatus, "utilities_status");
        e.Property(x => x.UtilitiesAmount).HasColumnName("utilities_amount").HasPrecision(12, 2);
        e.Property(x => x.MaxOccupancy).HasColumnName("max_occupancy");
        e.Property(x => x.CurrentOccupants).HasColumnName("current_occupants");
        e.Property(x => x.AvailableFrom).HasColumnName("available_from");
        e.Property(x => x.MinLeaseMonths).HasColumnName("min_lease_months");
        e.Property(x => x.MaxLeaseMonths).HasColumnName("max_lease_months");
        Enum(e, x => x.CookingPolicy, "cooking_policy");
        Enum(e, x => x.SmokingPolicy, "smoking_policy");
        Enum(e, x => x.VisitorPolicy, "visitor_policy");
        Enum(e, x => x.PetPolicy, "pet_policy");
        Enum(e, x => x.ForGender, "for_gender");
        Enum(e, x => x.Couples, "couples");
        Enum(e, x => x.Aircon, "aircon");
        Enum(e, x => x.Floor, "floor_level");
    }

    private static void ConfigurePublication(EntityTypeBuilder<ListingPublication> e)
    {
        e.ToTable("listing_publication", t => t.HasCheckConstraint("ck_listing_publication_kind", EnumText.CheckSql<PublicationKind>("kind")));
        e.HasKey(x => x.Id).HasName("pk_listing_publication");
        e.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        e.Property(x => x.ListingId).HasColumnName("listing_id");
        Enum(e, x => x.Kind, "kind");
        e.Property(x => x.At).HasColumnName("at");
        e.Property(x => x.ExpiresAt).HasColumnName("expires_at");
        e.HasIndex(x => new { x.ListingId, x.At }).HasDatabaseName("ix_listing_publication_listing_id_at");
    }

    private static void ConfigureRepost(EntityTypeBuilder<ListingRepost> e)
    {
        e.ToTable("listing_repost", t =>
        {
            t.HasCheckConstraint("ck_listing_repost_from_state", EnumText.CheckSql<ListingState>("from_state"));
            t.HasCheckConstraint("ck_listing_repost_price_basis", EnumText.CheckSql<PriceBasis>("price_basis"));
        });
        e.HasKey(x => x.Id).HasName("pk_listing_repost");
        e.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        e.Property(x => x.ListingId).HasColumnName("listing_id");
        e.Property(x => x.RepostedAt).HasColumnName("reposted_at");
        Enum(e, x => x.FromState, "from_state");
        e.Property(x => x.PriceAmount).HasColumnName("price_amount").HasPrecision(12, 2);
        e.Property(x => x.Currency).HasColumnName("currency").HasColumnType("char(3)");
        Enum(e, x => x.PriceBasis, "price_basis");
        e.Property(x => x.AvailableFrom).HasColumnName("available_from");
        e.HasIndex(x => new { x.ListingId, x.RepostedAt }).HasDatabaseName("ix_listing_repost_listing_id_reposted_at");
    }

    /// <summary>Wizard drafts (Phase 13): a checked JSON document; the unit number is encrypted in its own column.</summary>
    private static void ConfigureDraft(EntityTypeBuilder<ListingDraft> e)
    {
        e.ToTable("listing_draft", t => t.HasCheckConstraint("ck_listing_draft_data_size", $"octet_length(data::text) <= {DraftDocuments.MaxBytes * 2}"));
        e.HasKey(x => x.Id).HasName("pk_listing_draft");
        e.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        e.Property(x => x.AdvertiserId).HasColumnName("advertiser_id");
        e.Property(x => x.Version).HasColumnName("version").IsConcurrencyToken();
        e.Property(x => x.Data).HasColumnName("data").HasColumnType("jsonb");
        e.Property(x => x.UnitNumberProtected).HasColumnName("unit_number_enc");
        e.PrimitiveCollection(x => x.PhotoIds).HasColumnName("photo_ids");
        e.Property(x => x.CreatedAt).HasColumnName("created_at");
        e.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        e.HasIndex(x => new { x.AdvertiserId, x.UpdatedAt }).HasDatabaseName("ix_listing_draft_advertiser_id_updated_at");
        e.HasIndex(x => x.UpdatedAt).HasDatabaseName("ix_listing_draft_updated_at");
        e.HasIndex(x => x.PhotoIds).HasDatabaseName("ix_listing_draft_photo_ids").HasMethod("gin");
    }

    /// <summary>A listing's history (FR-LST-10, Phase 14): append-only, written with the listing's own transaction.</summary>
    private static void ConfigureHistory(EntityTypeBuilder<ListingHistoryEntry> e)
    {
        e.ToTable("listing_history", t =>
        {
            t.HasCheckConstraint("ck_listing_history_action", EnumText.CheckSql<ListingAction>("action"));
            t.HasCheckConstraint("ck_listing_history_state_after", EnumText.CheckSql<ListingState>("state_after"));
            t.HasCheckConstraint("ck_listing_history_changes", "cardinality(changes) <= 10");
        });
        e.HasKey(x => x.Id).HasName("pk_listing_history");
        e.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        e.Property(x => x.ListingId).HasColumnName("listing_id");
        e.Property(x => x.At).HasColumnName("at");
        Enum(e, x => x.Action, "action");
        Enum(e, x => x.StateAfter, "state_after");
        e.PrimitiveCollection(x => x.Changes).HasColumnName("changes").HasDefaultValueSql("'{}'::text[]");
        e.Property(x => x.PriceAmount).HasColumnName("price_amount").HasPrecision(12, 2);

        // Insertion order: entries of one command share their time (pause then archive, edit then hold).
        e.Property<long>(HistorySequence).HasColumnName("seq").UseIdentityAlwaysColumn();
        e.HasIndex(x => new { x.ListingId, x.At }).HasDatabaseName("ix_listing_history_listing_id_at");
    }

    /// <summary>Daily views and shares per listing (Phase 14). No viewer data; rows are added to by an upsert.</summary>
    private static void ConfigureDailyStat(EntityTypeBuilder<ListingDailyStatRow> e)
    {
        e.ToTable("listing_daily_stat", t => t.HasCheckConstraint("ck_listing_daily_stat_counts", "views >= 0 AND shares >= 0"));
        e.HasKey(x => new { x.ListingId, x.Day }).HasName("pk_listing_daily_stat");
        e.Property(x => x.ListingId).HasColumnName("listing_id");
        e.Property(x => x.Day).HasColumnName("day");
        e.Property(x => x.Views).HasColumnName("views");
        e.Property(x => x.Shares).HasColumnName("shares");
        e.HasIndex(x => x.Day).HasDatabaseName("ix_listing_daily_stat_day");
    }

    /// <summary>Transactional outbox (ADR-0005). The relay (Phase 07) sets <c>published_at</c> and counts attempts.</summary>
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

/// <summary>A row of <c>listing.listing_daily_stat</c> (no foreign key: counts may arrive for a listing being deleted).</summary>
internal sealed class ListingDailyStatRow
{
    public Guid ListingId { get; set; }

    public DateOnly Day { get; set; }

    public int Views { get; set; }

    public int Shares { get; set; }
}
