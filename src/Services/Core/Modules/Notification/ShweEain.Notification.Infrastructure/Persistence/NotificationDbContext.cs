using Microsoft.EntityFrameworkCore;
using ShweEain.BuildingBlocks.Infrastructure.Persistence;
using ShweEain.Notification.Domain;

namespace ShweEain.Notification.Infrastructure.Persistence;

/// <summary>EF Core model of schema <c>notification</c> (ADR-0016): the inbox, preferences and push devices.</summary>
public sealed class NotificationDbContext(DbContextOptions<NotificationDbContext> options) : DbContext(options)
{
    public const string Schema = "notification";
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    public DbSet<InboxNotification> Notifications => Set<InboxNotification>();

    public DbSet<NotificationPreference> Preferences => Set<NotificationPreference>();

    public DbSet<PushDevice> Devices => Set<PushDevice>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);

        var n = modelBuilder.Entity<InboxNotification>();
        n.ToTable("notification", t =>
        {
            t.HasCheckConstraint("ck_notification_kind", EnumText.CheckSql<NotificationKind>("kind"));
            t.HasCheckConstraint("ck_notification_push_status", EnumText.CheckSql<PushStatus>("push_status"));
            t.HasCheckConstraint("ck_notification_pushed", "(push_status = 'sent') = (pushed_at IS NOT NULL AND push_id IS NOT NULL)");
        });
        n.HasKey(x => x.Id).HasName("pk_notification");
        n.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        n.Property(x => x.UserId).HasColumnName("user_id");
        n.Property(x => x.Kind).HasColumnName("kind").HasMaxLength(40).HasConversion(EnumText.Converter<NotificationKind>());
        n.Property(x => x.SourceEventId).HasColumnName("source_event_id");
        n.Property(x => x.Data).HasColumnName("data").HasColumnType("jsonb");
        n.Property(x => x.CreatedAt).HasColumnName("created_at");
        n.Property(x => x.ReadAt).HasColumnName("read_at");
        n.Property(x => x.PushStatus).HasColumnName("push_status").HasMaxLength(20).HasConversion(EnumText.Converter<PushStatus>());
        n.Property(x => x.PushDueAt).HasColumnName("push_due_at");
        n.Property(x => x.PushedAt).HasColumnName("pushed_at");
        n.Property(x => x.PushClaimedAt).HasColumnName("push_claimed_at");
        n.Property(x => x.PushId).HasColumnName("push_id");
        n.Ignore(x => x.AwaitsPush);
        n.HasIndex(x => x.SourceEventId).IsUnique().HasDatabaseName("ux_notification_source_event");
        n.HasIndex(x => new { x.UserId, x.CreatedAt, x.Id }).HasDatabaseName("ix_notification_user_created");
        n.HasIndex(x => x.UserId).HasDatabaseName("ix_notification_user_unread").HasFilter("read_at IS NULL");
        n.HasIndex(x => x.PushDueAt).HasDatabaseName("ix_notification_push_due").HasFilter("push_status IN ('pending', 'digest')");
        n.HasIndex(x => x.CreatedAt).HasDatabaseName("ix_notification_created");
        n.HasIndex(x => new { x.UserId, x.PushedAt }).HasDatabaseName("ix_notification_user_pushed").HasFilter("push_status = 'sent'");

        var p = modelBuilder.Entity<NotificationPreference>();
        p.ToTable("preference");
        p.HasKey(x => x.UserId).HasName("pk_preference");
        p.Property(x => x.UserId).HasColumnName("user_id").ValueGeneratedNever();
        p.Property(x => x.PushEnabled).HasColumnName("push_enabled");
        p.Property(x => x.SavedSearchAlerts).HasColumnName("saved_search_alerts");
        p.Property(x => x.WantedAlerts).HasColumnName("wanted_alerts");
        p.Property(x => x.ExpiryReminders).HasColumnName("expiry_reminders");
        p.Property(x => x.Messages).HasColumnName("messages").HasDefaultValue(true);
        p.Property(x => x.MessageText).HasColumnName("message_text").HasDefaultValue(true);
        p.Property(x => x.UpdatedAt).HasColumnName("updated_at");

        var d = modelBuilder.Entity<PushDevice>();
        d.ToTable("device", t =>
        {
            t.HasCheckConstraint("ck_device_platform", EnumText.CheckSql<DevicePlatform>("platform"));
            t.HasCheckConstraint("ck_device_language", EnumText.CheckSql<NotificationLanguage>("language"));
        });
        d.HasKey(x => x.Id).HasName("pk_device");
        d.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        d.Property(x => x.UserId).HasColumnName("user_id");
        d.Property(x => x.Token).HasColumnName("token").HasMaxLength(8192);
        d.Property(x => x.Platform).HasColumnName("platform").HasMaxLength(20).HasConversion(EnumText.Converter<DevicePlatform>());
        d.Property(x => x.Language).HasColumnName("language").HasMaxLength(5).HasConversion(EnumText.Converter<NotificationLanguage>());
        d.Property(x => x.CreatedAt).HasColumnName("created_at");
        d.Property(x => x.LastSeenAt).HasColumnName("last_seen_at");
        d.HasIndex(x => x.Token).IsUnique().HasDatabaseName("ux_device_token");
        d.HasIndex(x => x.UserId).HasDatabaseName("ix_device_user");
    }
}
