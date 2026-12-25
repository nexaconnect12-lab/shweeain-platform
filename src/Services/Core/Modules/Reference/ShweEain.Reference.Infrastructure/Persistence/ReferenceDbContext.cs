using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ShweEain.BuildingBlocks.Infrastructure.Persistence;
using ShweEain.Reference.Domain;

namespace ShweEain.Reference.Infrastructure.Persistence;

/// <summary>EF Core model of schema <c>reference</c> (DATABASE_DESIGN.md §2): amenities and regulatory rules.</summary>
public sealed class ReferenceDbContext(DbContextOptions<ReferenceDbContext> options) : DbContext(options)
{
    public const string Schema = "reference";
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    public DbSet<AmenityCategory> AmenityCategories => Set<AmenityCategory>();

    public DbSet<Amenity> Amenities => Set<Amenity>();

    public DbSet<LifestyleOption> LifestyleOptions => Set<LifestyleOption>();

    /// <summary>Changes with every write of the row; the portal sends it back so nobody overwrites a newer change.</summary>
    internal const string RevisionProperty = "Revision";

    public DbSet<RegulatoryRule> RegulatoryRules => Set<RegulatoryRule>();

    internal DbSet<ReferenceImportRun> ImportRuns => Set<ReferenceImportRun>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);
        ConfigureCategory(modelBuilder.Entity<AmenityCategory>());
        ConfigureAmenity(modelBuilder.Entity<Amenity>());
        ConfigureRule(modelBuilder.Entity<RegulatoryRule>());
        ConfigureLifestyle(modelBuilder.Entity<LifestyleOption>());
        ConfigureImportRun(modelBuilder.Entity<ReferenceImportRun>());
    }

    private static void ConfigureCategory(EntityTypeBuilder<AmenityCategory> e)
    {
        e.ToTable("amenity_category", t => t.HasCheckConstraint("ck_amenity_category_sort_order", "sort_order >= 0"));
        e.HasKey(x => x.Id).HasName("pk_amenity_category");
        e.Property(x => x.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        e.Property(x => x.Key).HasColumnName("key").HasMaxLength(40);
        e.ComplexProperty(x => x.Name, Name);
        e.Property(x => x.SortOrder).HasColumnName("sort_order");
        e.HasIndex(x => x.Key).IsUnique().HasDatabaseName("ux_amenity_category_key");
    }

    private static void ConfigureAmenity(EntityTypeBuilder<Amenity> e)
    {
        e.ToTable("amenity", t => t.HasCheckConstraint("ck_amenity_sort_order", "sort_order >= 0"));
        e.HasKey(x => x.Id).HasName("pk_amenity");
        e.Property(x => x.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        e.Property(x => x.Key).HasColumnName("key").HasMaxLength(40);
        e.Property(x => x.CategoryId).HasColumnName("category_id");
        e.ComplexProperty(x => x.Name, Name);
        e.Property(x => x.IconKey).HasColumnName("icon_key").HasMaxLength(40);
        e.Property(x => x.IsActive).HasColumnName("is_active");
        e.Property(x => x.SortOrder).HasColumnName("sort_order");
        e.Property(x => x.EditedAt).HasColumnName("edited_at");
        e.Property<uint>(RevisionProperty).IsRowVersion(); // PostgreSQL's xmin: no column of its own
        e.HasOne(x => x.Category).WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_amenity_category");
        e.HasIndex(x => x.Key).IsUnique().HasDatabaseName("ux_amenity_key");
        e.HasIndex(x => x.CategoryId).HasDatabaseName("ix_amenity_category_id");
    }

    private static void ConfigureLifestyle(EntityTypeBuilder<LifestyleOption> e)
    {
        e.ToTable("lifestyle_option", t => t.HasCheckConstraint("ck_lifestyle_option_sort_order", "sort_order >= 0"));
        e.HasKey(x => x.Id).HasName("pk_lifestyle_option");
        e.Property(x => x.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        e.Property(x => x.Key).HasColumnName("key").HasMaxLength(40);
        e.ComplexProperty(x => x.Name, Name);
        e.Property(x => x.IsActive).HasColumnName("is_active");
        e.Property(x => x.SortOrder).HasColumnName("sort_order");
        e.HasIndex(x => x.Key).IsUnique().HasDatabaseName("ux_lifestyle_option_key");
    }

    private static void ConfigureRule(EntityTypeBuilder<RegulatoryRule> e)
    {
        e.ToTable("regulatory_rule", t =>
        {
            t.HasCheckConstraint("ck_regulatory_rule_kind", EnumText.CheckSql<RuleKind>("kind"));
            t.HasCheckConstraint("ck_regulatory_rule_review_status", EnumText.CheckSql<LegalReviewStatus>("review_status"));
            t.HasCheckConstraint("ck_regulatory_rule_value", "value BETWEEN 1 AND 1000");
            t.HasCheckConstraint("ck_regulatory_rule_dates", "effective_to IS NULL OR effective_to > effective_from");
            t.HasCheckConstraint("ck_regulatory_rule_area", "min_floor_area_sqm IS NULL OR min_floor_area_sqm > 0");
            t.HasCheckConstraint("ck_regulatory_rule_approved_reviewed", "review_status <> 'approved' OR reviewed_on IS NOT NULL");
            t.HasCheckConstraint("ck_regulatory_rule_country", "country_code ~ '^[A-Z]{2}$'");
        });
        e.HasKey(x => x.Id).HasName("pk_regulatory_rule");
        e.Property(x => x.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        e.Property(x => x.Key).HasColumnName("key").HasMaxLength(60);
        e.Property(x => x.CountryCode).HasColumnName("country_code").HasColumnType("char(2)");
        e.Property(x => x.Kind).HasColumnName("kind").HasMaxLength(30).HasConversion(EnumText.Converter<RuleKind>());
        e.Property(x => x.PropertyType).HasColumnName("property_type").HasMaxLength(40);
        e.Property(x => x.FlatType).HasColumnName("flat_type").HasMaxLength(40);
        e.Property(x => x.MinFloorAreaSqm).HasColumnName("min_floor_area_sqm").HasPrecision(9, 2);
        e.Property(x => x.Value).HasColumnName("value");
        e.Property(x => x.EffectiveFrom).HasColumnName("effective_from");
        e.Property(x => x.EffectiveTo).HasColumnName("effective_to");
        e.Property(x => x.SourceUrl).HasColumnName("source_url").HasMaxLength(RegulatoryRule.MaxSourceLength);
        e.Property(x => x.ReviewedOn).HasColumnName("reviewed_on");
        e.Property(x => x.ReviewStatus).HasColumnName("review_status").HasMaxLength(20).HasConversion(EnumText.Converter<LegalReviewStatus>());
        e.HasIndex(x => x.Key).IsUnique().HasDatabaseName("ux_regulatory_rule_key");
        e.HasIndex(x => new { x.CountryCode, x.Kind, x.PropertyType }).HasDatabaseName("ix_regulatory_rule_scope");
    }

    private static void ConfigureImportRun(EntityTypeBuilder<ReferenceImportRun> e)
    {
        e.ToTable("import_run", t => t.HasCheckConstraint("ck_import_run_checksum", "checksum ~ '^[0-9a-f]{64}$'"));
        e.HasKey(x => x.Id).HasName("pk_import_run");
        e.Property(x => x.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        e.Property(x => x.Dataset).HasColumnName("dataset").HasMaxLength(80);
        e.Property(x => x.Version).HasColumnName("version");
        e.Property(x => x.Checksum).HasColumnName("checksum").HasColumnType("char(64)");
        e.Property(x => x.Synthetic).HasColumnName("synthetic");
        e.Property(x => x.Source).HasColumnName("source").HasMaxLength(300);
        e.Property(x => x.Summary).HasColumnName("summary").HasColumnType("jsonb");
        e.Property(x => x.AppliedAt).HasColumnName("applied_at");
        e.HasIndex(x => new { x.Dataset, x.Version }).IsUnique().HasDatabaseName("ux_import_run_dataset_version");
    }

    private static void Name(ComplexPropertyBuilder<ReferenceName> name)
    {
        name.IsRequired();
        name.Property(x => x.En).HasColumnName("name_en").HasMaxLength(ReferenceName.MaxLength).IsRequired();
        name.Property(x => x.My).HasColumnName("name_my").HasMaxLength(ReferenceName.MaxLength);
    }
}

/// <summary>A record of one applied dataset version (idempotent imports).</summary>
internal sealed class ReferenceImportRun
{
    public int Id { get; set; }

    public required string Dataset { get; set; }

    public int Version { get; set; }

    public required string Checksum { get; set; }

    public bool Synthetic { get; set; }

    public string? Source { get; set; }

    public required string Summary { get; set; }

    public DateTimeOffset AppliedAt { get; set; }
}
