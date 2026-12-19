using Microsoft.EntityFrameworkCore;
using ShweEain.BuildingBlocks.Infrastructure.Persistence;
using ShweEain.Media.Domain;

namespace ShweEain.Media.Infrastructure.Persistence;

/// <summary>EF Core model of schema <c>media</c> (DATABASE_DESIGN.md §3): <c>media_asset</c> and <c>media_variant</c>.</summary>
public sealed class MediaDbContext(DbContextOptions<MediaDbContext> options) : DbContext(options)
{
    public const string Schema = "media";
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    public DbSet<MediaAsset> Assets => Set<MediaAsset>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);
        var e = modelBuilder.Entity<MediaAsset>();
        e.ToTable("media_asset", t =>
        {
            t.HasCheckConstraint("ck_media_asset_content_hash", "content_hash ~ '^[0-9a-f]{64}$'");
            t.HasCheckConstraint("ck_media_asset_original_bytes", "original_bytes > 0");
        });
        e.HasKey(x => x.Id).HasName("pk_media_asset");
        e.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        e.Property(x => x.OwnerId).HasColumnName("owner_id");
        e.Property(x => x.ContentHash).HasColumnName("content_hash").HasColumnType("char(64)");
        e.Property(x => x.OriginalBytes).HasColumnName("original_bytes");
        e.Property(x => x.CreatedAt).HasColumnName("created_at");
        e.HasIndex(x => x.OwnerId).HasDatabaseName("ix_media_asset_owner_id");
        e.HasIndex(x => x.ContentHash).HasDatabaseName("ix_media_asset_content_hash");
        e.HasIndex(x => x.CreatedAt).HasDatabaseName("ix_media_asset_created_at");
        e.OwnsMany(x => x.Variants, v =>
        {
            v.ToTable("media_variant", t =>
            {
                t.HasCheckConstraint("ck_media_variant_name", EnumText.CheckSql<PhotoVariant>("name"));
                t.HasCheckConstraint("ck_media_variant_size", "width > 0 AND height > 0 AND bytes > 0");
            });
            v.WithOwner().HasForeignKey("AssetId").HasConstraintName("fk_media_variant_media_asset");
            v.Property<Guid>("AssetId").HasColumnName("asset_id");
            v.Property(x => x.Name).HasColumnName("name").HasMaxLength(20).HasConversion(EnumText.Converter<PhotoVariant>());
            v.HasKey("AssetId", nameof(MediaVariant.Name)).HasName("pk_media_variant");
            v.Property(x => x.Width).HasColumnName("width");
            v.Property(x => x.Height).HasColumnName("height");
            v.Property(x => x.Bytes).HasColumnName("bytes");
            v.Property(x => x.StorageKey).HasColumnName("storage_key").HasMaxLength(200);
        });
        e.Navigation(x => x.Variants).UsePropertyAccessMode(PropertyAccessMode.Field).AutoInclude();
    }
}
