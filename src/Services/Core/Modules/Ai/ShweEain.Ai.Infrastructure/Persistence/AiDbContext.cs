using Microsoft.EntityFrameworkCore;
using ShweEain.Ai.Domain;
using ShweEain.BuildingBlocks.Infrastructure.Persistence;

namespace ShweEain.Ai.Infrastructure.Persistence;

/// <summary>EF Core model of schema <c>ai</c> (DATABASE_DESIGN.md §6, ADR-0027): what AI help was used and what it cost, never the texts.</summary>
public sealed class AiDbContext(DbContextOptions<AiDbContext> options) : DbContext(options)
{
    public const string Schema = "ai";
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    public DbSet<AiRequest> Requests => Set<AiRequest>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);

        var r = modelBuilder.Entity<AiRequest>();
        r.ToTable("request", t =>
        {
            t.HasCheckConstraint("ck_request_task", EnumText.CheckSql<AiTask>("task"));
            t.HasCheckConstraint("ck_request_status", EnumText.CheckSql<AiRequestStatus>("status"));
            t.HasCheckConstraint("ck_request_cost", "cost_micros >= 0 AND (status <> 'failed' OR cost_micros = 0)");
            t.HasCheckConstraint("ck_request_finished", "(status = 'started') = (finished_at IS NULL)");
        });
        r.HasKey(x => x.Id).HasName("pk_request");
        r.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        r.Property(x => x.UserId).HasColumnName("user_id");
        r.Property(x => x.Task).HasColumnName("task").HasMaxLength(20).HasConversion(EnumText.Converter<AiTask>());
        r.Property(x => x.Model).HasColumnName("model").HasMaxLength(AiRequest.MaxModelLength);
        r.Property(x => x.Status).HasColumnName("status").HasMaxLength(20).HasConversion(EnumText.Converter<AiRequestStatus>());
        r.Property(x => x.CostMicros).HasColumnName("cost_micros");
        r.Property(x => x.InputTokens).HasColumnName("input_tokens");
        r.Property(x => x.OutputTokens).HasColumnName("output_tokens");
        r.Property(x => x.StartedAt).HasColumnName("started_at");
        r.Property(x => x.FinishedAt).HasColumnName("finished_at");
        r.HasIndex(x => x.StartedAt).HasDatabaseName("ix_request_started_at");
        r.HasIndex(x => new { x.UserId, x.StartedAt }).HasDatabaseName("ix_request_user_started_at");
    }
}
