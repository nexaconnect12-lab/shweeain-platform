using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using NetTopologySuite.Geometries;
using ShweEain.Location.Domain;

namespace ShweEain.Location.Infrastructure.Persistence;

/// <summary>
/// EF Core model of schema <c>location</c> (DATABASE_DESIGN.md §2, MRT_SEARCH_DESIGN.md §1). Conventions from
/// DATABASE_DESIGN.md §1: snake_case names, enums as text with a CHECK constraint, no cross-schema foreign keys.
/// Points are <c>geography(Point, 4326)</c> with GiST indexes.
/// </summary>
public sealed class LocationDbContext(DbContextOptions<LocationDbContext> options) : DbContext(options)
{
    public const string Schema = "location";
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    /// <summary>Changes with every write of the row; the portal sends it back so nobody overwrites a newer change.</summary>
    internal const string RevisionProperty = "Revision";

    public DbSet<Country> Countries => Set<Country>();

    public DbSet<Area> Areas => Set<Area>();

    public DbSet<TransitLine> TransitLines => Set<TransitLine>();

    public DbSet<TransitStation> TransitStations => Set<TransitStation>();

    public DbSet<PostalAddress> PostalAddresses => Set<PostalAddress>();

    internal DbSet<ImportRun> ImportRuns => Set<ImportRun>();

    internal DbSet<LocationOutboxMessage> Outbox => Set<LocationOutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);
        // Extensions are created by infrastructure/database/init (the migrator role cannot create them). The
        // NetTopologySuite plugin still emits CREATE EXTENSION IF NOT EXISTS postgis, a no-op when it exists.

        ConfigureCountry(modelBuilder.Entity<Country>());
        ConfigureArea(modelBuilder.Entity<Area>());
        ConfigureLine(modelBuilder.Entity<TransitLine>());
        ConfigureStation(modelBuilder.Entity<TransitStation>());
        ConfigureStationLine(modelBuilder.Entity<StationLine>());
        ConfigurePostal(modelBuilder.Entity<PostalAddress>());
        ConfigureImportRun(modelBuilder.Entity<ImportRun>());
        ConfigureOutbox(modelBuilder.Entity<LocationOutboxMessage>());
    }

    /// <summary>Transactional outbox for master-data events (ADR-0005), published by the Core outbox relay.</summary>
    private static void ConfigureOutbox(EntityTypeBuilder<LocationOutboxMessage> e)
    {
        e.ToTable("outbox");
        e.HasKey(x => x.Id).HasName("pk_outbox");
        e.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        e.Property(x => x.EventType).HasColumnName("event_type").HasMaxLength(80);
        e.Property(x => x.EventVersion).HasColumnName("event_version");
        e.Property(x => x.AggregateKey).HasColumnName("aggregate_key").HasMaxLength(60);
        e.Property(x => x.AggregateVersion).HasColumnName("aggregate_version");
        e.Property(x => x.Payload).HasColumnName("payload").HasColumnType("jsonb");
        e.Property(x => x.OccurredAt).HasColumnName("occurred_at");
        e.Property<DateTimeOffset?>("PublishedAt").HasColumnName("published_at");
        e.Property<int>("Attempts").HasColumnName("attempts").HasDefaultValue(0);
        e.HasIndex(x => x.OccurredAt).HasDatabaseName("ix_outbox_unpublished").HasFilter("published_at IS NULL");
    }

    private static void ConfigureCountry(EntityTypeBuilder<Country> e)
    {
        e.ToTable("country", t =>
        {
            t.HasCheckConstraint("ck_country_code", "code ~ '^[A-Z]{2}$'");
            t.HasCheckConstraint("ck_country_currency", "currency_code ~ '^[A-Z]{3}$'");
        });
        e.HasKey(x => x.Code).HasName("pk_country");
        e.Property(x => x.Code).HasColumnName("code").HasColumnType("char(2)");
        Name(e.ComplexProperty(x => x.Name));
        e.Property(x => x.CurrencyCode).HasColumnName("currency_code").HasColumnType("char(3)");
        e.Property(x => x.TimeZoneId).HasColumnName("time_zone_id").HasMaxLength(64);
        e.Ignore(x => x.DefaultLanguages);
        e.Property<List<string>>("_defaultLanguages").HasColumnName("default_languages").HasColumnType("text[]");
        e.Property(x => x.PostalCodePattern).HasColumnName("postal_code_pattern").HasMaxLength(200);
        e.Property(x => x.AddressFormat).HasColumnName("address_format").HasMaxLength(200);
        e.Property(x => x.IsActive).HasColumnName("is_active");
    }

    private static void ConfigureArea(EntityTypeBuilder<Area> e)
    {
        e.ToTable("area", t => t.HasCheckConstraint("ck_area_type", EnumText.CheckSql<AreaType>("type")));
        e.HasKey(x => x.Id).HasName("pk_area");
        e.Property(x => x.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        e.Property(x => x.Key).HasColumnName("key").HasMaxLength(40);
        e.Property(x => x.CountryCode).HasColumnName("country_code").HasColumnType("char(2)");
        e.Property(x => x.ParentId).HasColumnName("parent_id");
        e.Property(x => x.Type).HasColumnName("type").HasMaxLength(20).HasConversion(EnumText.Converter<AreaType>());
        Name(e.ComplexProperty(x => x.Name));
        e.Property(x => x.EditedAt).HasColumnName("edited_at");
        e.Property<uint>(RevisionProperty).IsRowVersion(); // PostgreSQL's xmin: no column of its own
        e.HasIndex(x => new { x.CountryCode, x.Key }).IsUnique().HasDatabaseName("ux_area_country_key");
        e.HasIndex(x => x.ParentId).HasDatabaseName("ix_area_parent");
        e.HasOne(x => x.Parent).WithMany().HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_area_parent");
        e.HasOne<Country>().WithMany().HasForeignKey(x => x.CountryCode).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_area_country");
    }

    private static void ConfigureLine(EntityTypeBuilder<TransitLine> e)
    {
        e.ToTable("transit_line", t =>
        {
            t.HasCheckConstraint("ck_transit_line_transport_type", EnumText.CheckSql<TransportType>("transport_type"));
            t.HasCheckConstraint("ck_transit_line_colour", "colour ~ '^#[0-9A-F]{6}$'");
        });
        e.HasKey(x => x.Id).HasName("pk_transit_line");
        e.Property(x => x.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        e.Property(x => x.CountryCode).HasColumnName("country_code").HasColumnType("char(2)");
        e.Property(x => x.Code).HasColumnName("code").HasMaxLength(4);
        e.Property(x => x.TransportType).HasColumnName("transport_type").HasMaxLength(10).HasConversion(EnumText.Converter<TransportType>());
        e.Property(x => x.Colour).HasColumnName("colour").HasColumnType("char(7)");
        Name(e.ComplexProperty(x => x.Name));
        e.Property(x => x.SortOrder).HasColumnName("sort_order");
        e.Property(x => x.EditedAt).HasColumnName("edited_at");
        e.Property<uint>(RevisionProperty).IsRowVersion(); // PostgreSQL's xmin: no column of its own
        e.HasIndex(x => new { x.CountryCode, x.Code }).IsUnique().HasDatabaseName("ux_transit_line_country_code");
        e.HasOne<Country>().WithMany().HasForeignKey(x => x.CountryCode).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_transit_line_country");
    }

    private static void ConfigureStation(EntityTypeBuilder<TransitStation> e)
    {
        e.ToTable("transit_station", t => t.HasCheckConstraint("ck_transit_station_dates", "closed_on IS NULL OR closed_on > opened_on"));
        e.HasKey(x => x.Id).HasName("pk_transit_station");
        e.Property(x => x.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        e.Property(x => x.Key).HasColumnName("key").HasMaxLength(40);
        e.Property(x => x.CountryCode).HasColumnName("country_code").HasColumnType("char(2)");
        Name(e.ComplexProperty(x => x.Name));
        Point(e.Property(x => x.Location)).HasColumnName("location");
        e.Property(x => x.OpenedOn).HasColumnName("opened_on");
        e.Property(x => x.ClosedOn).HasColumnName("closed_on");
        e.Property(x => x.EditedAt).HasColumnName("edited_at");
        e.Property<uint>(RevisionProperty).IsRowVersion(); // PostgreSQL's xmin: no column of its own
        e.Ignore(x => x.IsInterchange);
        e.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.StationId).OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_transit_station_line_station");
        e.Navigation(x => x.Lines).HasField("_lines").UsePropertyAccessMode(PropertyAccessMode.Field);
        e.HasIndex(x => new { x.CountryCode, x.Key }).IsUnique().HasDatabaseName("ux_transit_station_country_key");
        e.HasIndex(x => x.Location).HasMethod("gist").HasDatabaseName("ix_transit_station_location");
        e.HasOne<Country>().WithMany().HasForeignKey(x => x.CountryCode).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_transit_station_country");
    }

    private static void ConfigureStationLine(EntityTypeBuilder<StationLine> e)
    {
        e.ToTable("transit_station_line", t => t.HasCheckConstraint("ck_transit_station_line_sequence", "sequence >= 1"));
        e.HasKey(x => new { x.StationId, x.LineId }).HasName("pk_transit_station_line");
        e.Property(x => x.StationId).HasColumnName("station_id");
        e.Property(x => x.LineId).HasColumnName("line_id");
        e.Property(x => x.StationCode).HasColumnName("station_code").HasMaxLength(5);
        e.Property(x => x.Sequence).HasColumnName("sequence");
        e.HasOne(x => x.Line).WithMany().HasForeignKey(x => x.LineId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_transit_station_line_line");
        e.HasIndex(x => x.LineId).HasDatabaseName("ix_transit_station_line_line_id");
        // Station codes and sequences are unique per line through DEFERRABLE constraints created in SQL by the
        // InitialLocation migration, not through EF unique indexes: an update that swaps two codes or shifts sequences
        // is unique only once every row is written, which a deferred check allows (EF would refuse it as a cycle).
    }

    private static void ConfigurePostal(EntityTypeBuilder<PostalAddress> e)
    {
        e.ToTable("postal_lookup");
        e.HasKey(x => new { x.CountryCode, x.PostalCode }).HasName("pk_postal_lookup");
        e.Property(x => x.CountryCode).HasColumnName("country_code").HasColumnType("char(2)");
        e.Property(x => x.PostalCode).HasColumnName("postal_code").HasMaxLength(12);
        e.Property(x => x.Block).HasColumnName("block").HasMaxLength(PostalAddress.MaxPartLength);
        e.Property(x => x.Street).HasColumnName("street").HasMaxLength(PostalAddress.MaxPartLength);
        e.Property(x => x.Building).HasColumnName("building").HasMaxLength(PostalAddress.MaxPartLength);
        Point(e.Property(x => x.Location)).HasColumnName("location");
        e.HasIndex(x => x.Location).HasMethod("gist").HasDatabaseName("ix_postal_lookup_location");
        e.Property(x => x.AreaId).HasColumnName("area_id");
        e.HasOne(x => x.Area).WithMany().HasForeignKey(x => x.AreaId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_postal_lookup_area");
        e.HasIndex(x => x.AreaId).HasDatabaseName("ix_postal_lookup_area_id");
        e.HasOne<Country>().WithMany().HasForeignKey(x => x.CountryCode).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_postal_lookup_country");
    }

    private static void ConfigureImportRun(EntityTypeBuilder<ImportRun> e)
    {
        e.ToTable("import_run", t => t.HasCheckConstraint("ck_import_run_checksum", "checksum ~ '^[0-9a-f]{64}$'"));
        e.HasKey(x => x.Id).HasName("pk_import_run");
        e.Property(x => x.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        e.Property(x => x.Dataset).HasColumnName("dataset").HasMaxLength(80);
        e.Property(x => x.Version).HasColumnName("version");
        e.Property(x => x.Checksum).HasColumnName("checksum").HasColumnType("char(64)");
        e.Property(x => x.Synthetic).HasColumnName("synthetic");
        e.Property(x => x.Source).HasColumnName("source").HasMaxLength(200);
        e.Property(x => x.Summary).HasColumnName("summary").HasColumnType("jsonb");
        e.Property(x => x.AppliedAt).HasColumnName("applied_at");
        e.HasIndex(x => new { x.Dataset, x.Version }).IsUnique().HasDatabaseName("ux_import_run_dataset_version");
    }

    private static void Name(ComplexPropertyBuilder<LocalizedName> name)
    {
        name.IsRequired();
        name.Property(x => x.En).HasColumnName("name_en").HasMaxLength(LocalizedName.MaxLength).IsRequired();
        name.Property(x => x.My).HasColumnName("name_my").HasMaxLength(LocalizedName.MaxLength);
    }

    private static PropertyBuilder<GeoPoint> Point(PropertyBuilder<GeoPoint> property) =>
        property.HasColumnType("geography(Point, 4326)").HasConversion(GeoPointConverter);

    private static readonly ValueConverter<GeoPoint, Point> GeoPointConverter = new(
        p => new Point(p.Longitude, p.Latitude) { SRID = 4326 },
        p => GeoPoint.Create(p.Y, p.X));
}

/// <summary>An integration event row for <c>location.outbox</c> (DOMAIN_EVENTS.md §2).</summary>
internal sealed record LocationOutboxMessage(
    Guid Id,
    string EventType,
    int EventVersion,
    string AggregateKey,
    long AggregateVersion,
    string Payload,
    DateTimeOffset OccurredAt);

/// <summary>A record of one applied dataset version (idempotent imports).</summary>
internal sealed class ImportRun
{
    public int Id { get; set; }

    public required string Dataset { get; set; }

    public int Version { get; set; }

    public required string Checksum { get; set; }

    public bool Synthetic { get; set; }

    public string? Source { get; set; }

    /// <summary>Counts per record kind as JSON.</summary>
    public required string Summary { get; set; }

    public DateTimeOffset AppliedAt { get; set; }
}
