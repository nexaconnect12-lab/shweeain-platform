using Microsoft.EntityFrameworkCore;
using ShweEain.Admin.Domain;
using ShweEain.BuildingBlocks.Infrastructure.Persistence;

namespace ShweEain.Admin.Infrastructure.Persistence;

/// <summary>
/// EF Core model of schema <c>admin</c> (DATABASE_DESIGN.md §5b, Phase 20, ADR-0018): report cases, the reports in them,
/// suspensions and the append-only audit log. Enum values are snake_case text with CHECK constraints.
/// </summary>
public sealed class AdminDbContext(DbContextOptions<AdminDbContext> options) : DbContext(options)
{
    public const string Schema = "admin";
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    public DbSet<ReportCase> Cases => Set<ReportCase>();

    public DbSet<UserReport> Reports => Set<UserReport>();

    public DbSet<Suspension> Suspensions => Set<Suspension>();

    public DbSet<AuditEntry> Audit => Set<AuditEntry>();

    public DbSet<BlockedIdentity> BlockedIdentities => Set<BlockedIdentity>();

    public DbSet<ScreenedAccount> ScreenedAccounts => Set<ScreenedAccount>();

    public DbSet<AdRulesVersion> AdRules => Set<AdRulesVersion>();

    public DbSet<AiSettingsVersion> AiSettings => Set<AiSettingsVersion>();

    public DbSet<Appeal> Appeals => Set<Appeal>();

    public DbSet<Feedback> Feedback => Set<Feedback>();

    public DbSet<FeedbackScreenshot> FeedbackScreenshots => Set<FeedbackScreenshot>();

    public DbSet<AppError> AppErrors => Set<AppError>();

    public DbSet<StaffNotice> StaffNotices => Set<StaffNotice>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);

        var c = modelBuilder.Entity<ReportCase>();
        c.ToTable("report_case", t =>
        {
            t.HasCheckConstraint("ck_report_case_subject_kind", EnumText.CheckSql<ReportSubjectKind>("subject_kind"));
            t.HasCheckConstraint("ck_report_case_status", EnumText.CheckSql<CaseStatus>("status"));
            t.HasCheckConstraint("ck_report_case_outcome", EnumText.CheckSql<CaseOutcome>("outcome"));
            t.HasCheckConstraint("ck_report_case_priority", "priority IN (0, 1)");
            t.HasCheckConstraint("ck_report_case_closed", "(status = 'open') = (closed_at IS NULL) AND (status = 'open') = (closed_by IS NULL) AND (status = 'resolved') = (outcome IS NOT NULL)");
            t.HasCheckConstraint("ck_report_case_count", "report_count >= 0");
        });
        c.HasKey(x => x.Id).HasName("pk_report_case");
        c.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        c.Property(x => x.SubjectKind).HasColumnName("subject_kind").HasMaxLength(40).HasConversion(EnumText.Converter<ReportSubjectKind>());
        c.Property(x => x.SubjectId).HasColumnName("subject_id");
        c.Property(x => x.ReportedUserId).HasColumnName("reported_user_id");
        c.Property(x => x.Status).HasColumnName("status").HasMaxLength(20).HasConversion(EnumText.Converter<CaseStatus>());
        c.Property(x => x.Priority).HasColumnName("priority");
        c.Property(x => x.OpenedAt).HasColumnName("opened_at");
        c.Property(x => x.LastReportAt).HasColumnName("last_report_at");
        c.Property(x => x.ReportCount).HasColumnName("report_count");
        c.Property(x => x.DueAt).HasColumnName("due_at");
        c.Property(x => x.ClosedAt).HasColumnName("closed_at");
        c.Property(x => x.ClosedBy).HasColumnName("closed_by");
        c.Property(x => x.Outcome).HasColumnName("outcome").HasMaxLength(40).HasConversion(EnumText.Converter<CaseOutcome>());
        c.Property(x => x.Note).HasColumnName("note").HasMaxLength(ReportCase.MaxNoteLength);
        c.Ignore(x => x.IsUrgent);
        c.HasIndex(x => new { x.SubjectKind, x.SubjectId, x.ReportedUserId }).IsUnique().HasFilter("status = 'open'").HasDatabaseName("ux_report_case_open_subject");
        c.HasIndex(x => new { x.Status, x.Priority, x.OpenedAt, x.Id }).HasDatabaseName("ix_report_case_queue");
        c.HasIndex(x => new { x.ReportedUserId, x.OpenedAt }).HasDatabaseName("ix_report_case_reported");
        c.HasIndex(x => new { x.SubjectId, x.SubjectKind }).HasDatabaseName("ix_report_case_subject");
        c.Property(x => x.AboutKind).HasColumnName("about_kind").HasMaxLength(20).HasConversion(EnumText.Converter<ReportSubjectKind>());
        c.Property(x => x.AboutId).HasColumnName("about_id");
        c.HasIndex(x => x.AboutId).HasFilter("about_id IS NOT NULL").HasDatabaseName("ix_report_case_about");
        c.HasIndex(x => x.ClosedAt).HasFilter("closed_at IS NOT NULL").HasDatabaseName("ix_report_case_closed");

        var r = modelBuilder.Entity<UserReport>();
        r.ToTable("user_report", t =>
        {
            t.HasCheckConstraint("ck_user_report_subject_kind", EnumText.CheckSql<ReportSubjectKind>("subject_kind"));
            t.HasCheckConstraint("ck_user_report_reason", EnumText.CheckSql<ReportReason>("reason"));
            t.HasCheckConstraint("ck_user_report_source", "(subject_kind = 'conversation') = (source_report_id IS NOT NULL)");
        });
        r.HasKey(x => x.Id).HasName("pk_user_report");
        r.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        r.Property(x => x.CaseId).HasColumnName("case_id");
        r.Property(x => x.SubjectKind).HasColumnName("subject_kind").HasMaxLength(40).HasConversion(EnumText.Converter<ReportSubjectKind>());
        r.Property(x => x.SubjectId).HasColumnName("subject_id");
        r.Property(x => x.ReporterId).HasColumnName("reporter_id");
        r.Property(x => x.ReportedUserId).HasColumnName("reported_user_id");
        r.Property(x => x.Reason).HasColumnName("reason").HasMaxLength(40).HasConversion(EnumText.Converter<ReportReason>());
        r.Property(x => x.Details).HasColumnName("details").HasMaxLength(UserReport.MaxDetailsLength);
        r.Property(x => x.SourceReportId).HasColumnName("source_report_id");
        r.Property(x => x.CreatedAt).HasColumnName("created_at");
        r.HasOne<ReportCase>().WithMany().HasForeignKey(x => x.CaseId).HasConstraintName("fk_user_report_case").OnDelete(DeleteBehavior.Restrict);
        r.HasIndex(x => x.CaseId).HasDatabaseName("ix_user_report_case");
        r.HasIndex(x => new { x.ReporterId, x.CreatedAt }).HasDatabaseName("ix_user_report_reporter");
        r.HasIndex(x => new { x.ReporterId, x.SubjectKind, x.SubjectId }).HasDatabaseName("ix_user_report_reporter_subject");
        r.HasIndex(x => x.SourceReportId).IsUnique().HasFilter("source_report_id IS NOT NULL").HasDatabaseName("ux_user_report_source");

        var s = modelBuilder.Entity<Suspension>();
        s.ToTable("suspension", t =>
        {
            t.HasCheckConstraint("ck_suspension_reason", EnumText.CheckSql<SuspensionReason>("reason"));
            t.HasCheckConstraint("ck_suspension_lifted", "(lifted_at IS NULL) = (lifted_by IS NULL)");
        });
        s.HasKey(x => x.Id).HasName("pk_suspension");
        s.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        s.Property(x => x.UserId).HasColumnName("user_id");
        s.Property(x => x.Reason).HasColumnName("reason").HasMaxLength(40).HasConversion(EnumText.Converter<SuspensionReason>());
        s.Property(x => x.Note).HasColumnName("note").HasMaxLength(Suspension.MaxNoteLength);
        s.Property(x => x.SuspendedBy).HasColumnName("suspended_by");
        s.Property(x => x.SuspendedAt).HasColumnName("suspended_at");
        s.Property(x => x.LiftedBy).HasColumnName("lifted_by");
        s.Property(x => x.LiftedAt).HasColumnName("lifted_at");
        s.Property(x => x.LiftNote).HasColumnName("lift_note").HasMaxLength(Suspension.MaxNoteLength);
        s.Property(x => x.AccountDeletedAt).HasColumnName("account_deleted_at");
        s.Ignore(x => x.IsActive);
        s.HasIndex(x => x.UserId).IsUnique().HasFilter("lifted_at IS NULL").HasDatabaseName("ux_suspension_active");
        s.HasIndex(x => new { x.UserId, x.SuspendedAt }).HasDatabaseName("ix_suspension_user");

        // Appeals (ADR-0025): one per decision; the subject of a suspension appeal is the suspension.
        var p = modelBuilder.Entity<Appeal>();
        p.ToTable("appeal", t =>
        {
            t.HasCheckConstraint("ck_appeal_subject_kind", EnumText.CheckSql<AppealSubjectKind>("subject_kind"));
            t.HasCheckConstraint("ck_appeal_channel", EnumText.CheckSql<AppealChannel>("channel"));
            t.HasCheckConstraint("ck_appeal_status", EnumText.CheckSql<AppealStatus>("status"));
            t.HasCheckConstraint("ck_appeal_closed", "(status = 'open') = (closed_at IS NULL) AND (status = 'open') = (closed_by IS NULL)");
            t.HasCheckConstraint("ck_appeal_recorded", "(channel = 'email') = (recorded_by IS NOT NULL)");
            t.HasCheckConstraint("ck_appeal_decider", "status NOT IN ('accepted', 'declined') OR (closed_by <> decision_by AND closed_by <> user_id)");
        });
        p.HasKey(x => x.Id).HasName("pk_appeal");
        p.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        p.Property(x => x.SubjectKind).HasColumnName("subject_kind").HasMaxLength(40).HasConversion(EnumText.Converter<AppealSubjectKind>());
        p.Property(x => x.SubjectId).HasColumnName("subject_id");
        p.Property(x => x.UserId).HasColumnName("user_id");
        p.Property(x => x.DecisionBy).HasColumnName("decision_by");
        p.Property(x => x.DecisionAt).HasColumnName("decision_at");
        p.Property(x => x.DecisionReason).HasColumnName("decision_reason").HasMaxLength(80);
        p.Property(x => x.Channel).HasColumnName("channel").HasMaxLength(20).HasConversion(EnumText.Converter<AppealChannel>());
        p.Property(x => x.Explanation).HasColumnName("explanation").HasMaxLength(Appeal.MaxExplanationLength);
        p.Property(x => x.RecordedBy).HasColumnName("recorded_by");
        p.Property(x => x.CreatedAt).HasColumnName("created_at");
        p.Property(x => x.DueAt).HasColumnName("due_at");
        p.Property(x => x.Status).HasColumnName("status").HasMaxLength(20).HasConversion(EnumText.Converter<AppealStatus>());
        p.Property(x => x.ClosedBy).HasColumnName("closed_by");
        p.Property(x => x.ClosedAt).HasColumnName("closed_at");
        p.Property(x => x.Note).HasColumnName("note").HasMaxLength(Appeal.MaxNoteLength);
        p.HasIndex(x => new { x.SubjectId, x.SubjectKind, x.DecisionAt }).IsUnique().HasDatabaseName("ux_appeal_decision");
        p.HasIndex(x => new { x.Status, x.CreatedAt, x.Id }).HasDatabaseName("ix_appeal_queue");
        p.HasIndex(x => new { x.UserId, x.CreatedAt }).HasDatabaseName("ix_appeal_user");
        p.HasIndex(x => x.ClosedAt).HasFilter("closed_at IS NOT NULL").HasDatabaseName("ix_appeal_closed");

        var b = modelBuilder.Entity<BlockedIdentity>();
        b.ToTable("blocked_identity", t =>
        {
            t.HasCheckConstraint("ck_blocked_identity_hash", "email_hash ~ '^[0-9a-f]{64}$'");
            t.HasCheckConstraint("ck_blocked_identity_reason", EnumText.CheckSql<SuspensionReason>("reason"));
        });
        b.HasKey(x => x.EmailHash).HasName("pk_blocked_identity");
        b.Property(x => x.EmailHash).HasColumnName("email_hash").HasMaxLength(64).IsFixedLength();
        b.Property(x => x.Reason).HasColumnName("reason").HasMaxLength(40).HasConversion(EnumText.Converter<SuspensionReason>());
        b.Property(x => x.CreatedAt).HasColumnName("created_at");
        b.Property(x => x.ExpiresAt).HasColumnName("expires_at");

        var n = modelBuilder.Entity<ScreenedAccount>();
        n.ToTable("screened_account");
        n.HasKey(x => x.UserId).HasName("pk_screened_account");
        n.Property(x => x.UserId).HasColumnName("user_id").ValueGeneratedNever();
        n.Property(x => x.ScreenedAt).HasColumnName("screened_at");

        var a = modelBuilder.Entity<AuditEntry>();
        a.ToTable("audit_log", t =>
        {
            t.HasCheckConstraint("ck_audit_log_sequence", "sequence >= 1");
            t.HasCheckConstraint("ck_audit_log_hashes", "previous_hash ~ '^[0-9a-f]{64}$' AND hash ~ '^[0-9a-f]{64}$'");
        });
        a.HasKey(x => x.Sequence).HasName("pk_audit_log");
        a.Property(x => x.Sequence).HasColumnName("sequence").ValueGeneratedNever();
        a.Property(x => x.OccurredAt).HasColumnName("occurred_at");
        a.Property(x => x.ActorId).HasColumnName("actor_id");
        a.Property(x => x.ActorRoles).HasColumnName("actor_roles").HasMaxLength(200);
        a.Property(x => x.Action).HasColumnName("action").HasMaxLength(80);
        a.Property(x => x.TargetKind).HasColumnName("target_kind").HasMaxLength(40);
        a.Property(x => x.TargetId).HasColumnName("target_id").HasMaxLength(80);
        a.Property(x => x.Reason).HasColumnName("reason").HasMaxLength(80);
        a.Property(x => x.Details).HasColumnName("details").HasMaxLength(AuditEntry.MaxDetailsLength);
        a.Property(x => x.CorrelationId).HasColumnName("correlation_id").HasMaxLength(100);
        a.Property(x => x.PreviousHash).HasColumnName("previous_hash").HasMaxLength(64).IsFixedLength();
        a.Property(x => x.Hash).HasColumnName("hash").HasMaxLength(64).IsFixedLength();
        a.HasIndex(x => x.Hash).IsUnique().HasDatabaseName("ux_audit_log_hash");
        a.HasIndex(x => new { x.ActorId, x.Sequence }).HasDatabaseName("ix_audit_log_actor");
        a.HasIndex(x => new { x.TargetId, x.Sequence }).HasDatabaseName("ix_audit_log_target");

        // Feedback from the website: nobody's account is attached.
        var f = modelBuilder.Entity<Feedback>();
        f.ToTable("feedback", t =>
        {
            t.HasCheckConstraint("ck_feedback_topic", EnumText.CheckSql<FeedbackTopic>("topic"));
            t.HasCheckConstraint("ck_feedback_status", EnumText.CheckSql<FeedbackStatus>("status"));
            t.HasCheckConstraint("ck_feedback_language", "language IN ('my', 'en')");
            t.HasCheckConstraint("ck_feedback_done", "(status = 'done') = (done_at IS NOT NULL) AND (status = 'done') = (done_by IS NOT NULL)");
        });
        f.HasKey(x => x.Id).HasName("pk_feedback");
        f.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        f.Property(x => x.Topic).HasColumnName("topic").HasMaxLength(20).HasConversion(EnumText.Converter<FeedbackTopic>());
        f.Property(x => x.Text).HasColumnName("text").HasMaxLength(Domain.Feedback.MaxTextLength);
        f.Property(x => x.Email).HasColumnName("email").HasMaxLength(Domain.Feedback.MaxEmailLength);
        f.Property(x => x.Language).HasColumnName("language").HasMaxLength(2);
        f.Property(x => x.HasScreenshot).HasColumnName("has_screenshot");
        f.Property(x => x.CreatedAt).HasColumnName("created_at");
        f.Property(x => x.Status).HasColumnName("status").HasMaxLength(20).HasConversion(EnumText.Converter<FeedbackStatus>());
        f.Property(x => x.DoneBy).HasColumnName("done_by");
        f.Property(x => x.DoneAt).HasColumnName("done_at");
        f.HasIndex(x => new { x.Status, x.CreatedAt, x.Id }).HasDatabaseName("ix_feedback_queue");
        f.HasIndex(x => x.CreatedAt).HasDatabaseName("ix_feedback_created");

        var g = modelBuilder.Entity<FeedbackScreenshot>();
        g.ToTable("feedback_screenshot");
        g.HasKey(x => x.FeedbackId).HasName("pk_feedback_screenshot");
        g.Property(x => x.FeedbackId).HasColumnName("feedback_id").ValueGeneratedNever();
        g.Property(x => x.Jpeg).HasColumnName("jpeg");
        g.HasOne<Feedback>().WithOne().HasForeignKey<FeedbackScreenshot>(x => x.FeedbackId).HasConstraintName("fk_feedback_screenshot").OnDelete(DeleteBehavior.Cascade);

        // Errors inside the app: nothing says whose phone it was.
        var ae = modelBuilder.Entity<AppError>();
        ae.ToTable("app_error", t =>
        {
            t.HasCheckConstraint("ck_app_error_platform", EnumText.CheckSql<AppPlatform>("platform"));
            t.HasCheckConstraint("ck_app_error_count", "count >= 1 AND build >= 1");
        });
        ae.HasKey(x => x.Id).HasName("pk_app_error");
        ae.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        ae.Property(x => x.Fingerprint).HasColumnName("fingerprint").HasMaxLength(64);
        ae.Property(x => x.Platform).HasColumnName("platform").HasMaxLength(10).HasConversion(EnumText.Converter<AppPlatform>());
        ae.Property(x => x.Build).HasColumnName("build");
        ae.Property(x => x.Kind).HasColumnName("kind").HasMaxLength(AppError.MaxKindLength);
        ae.Property(x => x.Page).HasColumnName("page").HasMaxLength(AppError.MaxPageLength);
        ae.Property(x => x.Trace).HasColumnName("trace").HasMaxLength(AppError.MaxTraceLength);
        ae.Property(x => x.Count).HasColumnName("count");
        ae.Property(x => x.FirstSeen).HasColumnName("first_seen");
        ae.Property(x => x.LastSeen).HasColumnName("last_seen");
        ae.HasIndex(x => x.Fingerprint).IsUnique().HasDatabaseName("ux_app_error_fingerprint");
        ae.HasIndex(x => x.LastSeen).HasDatabaseName("ix_app_error_last_seen");
        ae.HasIndex(x => x.FirstSeen).HasDatabaseName("ix_app_error_first_seen");

        // What staff were told by e-mail (K-219).
        var w = modelBuilder.Entity<StaffNotice>();
        w.ToTable("staff_notice", t => t.HasCheckConstraint("ck_staff_notice_kind", EnumText.CheckSql<WaitingKind>("kind")));
        w.HasKey(x => new { x.Kind, x.ItemId }).HasName("pk_staff_notice");
        w.Property(x => x.Kind).HasColumnName("kind").HasMaxLength(20).HasConversion(EnumText.Converter<WaitingKind>());
        w.Property(x => x.ItemId).HasColumnName("item_id");
        w.Property(x => x.NotifiedAt).HasColumnName("notified_at");
        w.Property(x => x.RemindedAt).HasColumnName("reminded_at");
        w.Property(x => x.GoneAt).HasColumnName("gone_at");
        w.Ignore(x => x.LastNoticeAt);

        // AI help (ADR-0027): the same pattern as the ad rules below.
        var h = modelBuilder.Entity<AiSettingsVersion>();
        h.ToTable("ai_settings", t => t.HasCheckConstraint("ck_ai_settings_range",
            $"{Between("monthly_budget_usd", Domain.AiSettings.MonthlyBudget)} AND {Between("requests_per_day", Domain.AiSettings.DailyRequests)}"));
        h.HasKey(x => x.Id).HasName("pk_ai_settings");
        h.Property(x => x.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        h.Property(x => x.ChangedBy).HasColumnName("changed_by");
        h.Property(x => x.ChangedAt).HasColumnName("changed_at");
        h.ComplexProperty(x => x.Settings, s =>
        {
            s.Property(x => x.Enabled).HasColumnName("enabled");
            s.Property(x => x.MonthlyBudgetUsd).HasColumnName("monthly_budget_usd");
            s.Property(x => x.RequestsPerDay).HasColumnName("requests_per_day");
        });

        // Ad rules (ADR-0023): only ever added to; the newest row applies. The bounds repeat AdRules.Validate.
        var v = modelBuilder.Entity<AdRulesVersion>();
        v.ToTable("ad_rules", t =>
        {
            t.HasCheckConstraint("ck_ad_rules_review", "listing_review IN ('flagged', 'all') AND wanted_review IN ('flagged', 'all')");
            t.HasCheckConstraint("ck_ad_rules_range", $"""
                {Between("listing_validity_days", Domain.AdRules.ValidityDays)} AND {Between("listing_repost_hours", Domain.AdRules.RepostHours)}
                AND {Between("listing_reminder_days", Domain.AdRules.ReminderDays)} AND listing_reminder_days < listing_validity_days
                AND {Between("listing_max_drafts", Domain.AdRules.MaxDrafts)} AND {Between("listing_max_photos", Domain.AdRules.MaxPhotos)}
                AND {Between("wanted_validity_days", Domain.AdRules.ValidityDays)} AND {Between("wanted_repost_hours", Domain.AdRules.RepostHours)}
                AND {Between("wanted_max_open_ads", Domain.AdRules.MaxOpenAds)}
                AND {Between("listing_days_after_move_in", Domain.AdRules.DaysAfterMoveIn)} AND {Between("wanted_days_after_move_in", Domain.AdRules.DaysAfterMoveIn)}
                AND {Between("listing_max_validity_days", Domain.AdRules.MaxValidityDays)} AND listing_max_validity_days >= listing_validity_days
                AND {Between("wanted_max_validity_days", Domain.AdRules.MaxValidityDays)} AND wanted_max_validity_days >= wanted_validity_days
                AND {Between("listing_check_days", Domain.AdRules.CheckDays)} AND {Between("listing_answer_days", Domain.AdRules.AnswerDays)}
                """.ReplaceLineEndings(" "));
        });
        v.HasKey(x => x.Id).HasName("pk_ad_rules");
        v.Property(x => x.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        v.Property(x => x.ChangedBy).HasColumnName("changed_by");
        v.Property(x => x.ChangedAt).HasColumnName("changed_at");
        v.ComplexProperty(x => x.Rules, r =>
        {
            r.Property(x => x.ListingValidityDays).HasColumnName("listing_validity_days");
            r.Property(x => x.ListingRepostHours).HasColumnName("listing_repost_hours");
            r.Property(x => x.ListingReminderDays).HasColumnName("listing_reminder_days");
            r.Property(x => x.ListingReview).HasColumnName("listing_review").HasMaxLength(20).HasConversion(EnumText.Converter<AdReviewMode>());
            r.Property(x => x.ListingReviewFirst).HasColumnName("listing_review_first");
            r.Property(x => x.ListingMaxDrafts).HasColumnName("listing_max_drafts");
            r.Property(x => x.ListingMaxPhotos).HasColumnName("listing_max_photos");
            r.Property(x => x.WantedValidityDays).HasColumnName("wanted_validity_days");
            r.Property(x => x.WantedRepostHours).HasColumnName("wanted_repost_hours");
            r.Property(x => x.WantedReview).HasColumnName("wanted_review").HasMaxLength(20).HasConversion(EnumText.Converter<AdReviewMode>());
            r.Property(x => x.WantedMaxOpenAds).HasColumnName("wanted_max_open_ads");
            r.Property(x => x.ListingDaysAfterMoveIn).HasColumnName("listing_days_after_move_in");
            r.Property(x => x.ListingMaxValidityDays).HasColumnName("listing_max_validity_days");
            r.Property(x => x.ListingCheckDays).HasColumnName("listing_check_days");
            r.Property(x => x.ListingAnswerDays).HasColumnName("listing_answer_days");
            r.Property(x => x.WantedDaysAfterMoveIn).HasColumnName("wanted_days_after_move_in");
            r.Property(x => x.WantedMaxValidityDays).HasColumnName("wanted_max_validity_days");
        });

        static string Between(string column, AdRuleLimit limit) => $"{column} >= {limit.Min} AND {column} <= {limit.Max}"; // not BETWEEN: PostgreSQL writes that back differently after a restore
    }
}
