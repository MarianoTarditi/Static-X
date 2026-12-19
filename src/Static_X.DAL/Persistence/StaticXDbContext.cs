using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Text;
using Entity;

namespace DAL
{
    public class StaticXDbContext : IdentityUserContext<IdentityAccount>
    {
        public StaticXDbContext(DbContextOptions<StaticXDbContext> options) : base(options)
        {
        }

        public DbSet<Student> Alumnos => Set<Student>();
        public DbSet<Gym> Gimnasios => Set<Gym>();
        public DbSet<ActivationInvitation> ActivationInvitations => Set<ActivationInvitation>();
        public DbSet<ActivationOutbox> ActivationOutbox => Set<ActivationOutbox>();
        public DbSet<GymProvisioningRecord> ProvisioningRequests => Set<GymProvisioningRecord>();
        public DbSet<PasswordRecoveryOutbox> PasswordRecoveryOutbox => Set<PasswordRecoveryOutbox>();
        public DbSet<TenantInvitationRequest> TenantInvitationRequests => Set<TenantInvitationRequest>();
        public DbSet<Payment> Payments => Set<Payment>();
        public DbSet<ReceptionAttempt> ReceptionAttempts => Set<ReceptionAttempt>();
        public DbSet<GymClassSession> GymClassSessions => Set<GymClassSession>();
        public DbSet<ClassBooking> ClassBookings => Set<ClassBooking>();
        public DbSet<ClassAttendance> ClassAttendances => Set<ClassAttendance>();
        public DbSet<ClassWaitlistEntry> ClassWaitlistEntries => Set<ClassWaitlistEntry>();
        public DbSet<ClassWaitlistHold> ClassWaitlistHolds => Set<ClassWaitlistHold>();
        public DbSet<ClassWaitlistNotice> ClassWaitlistNotices => Set<ClassWaitlistNotice>();
        public DbSet<WaitlistWhatsAppConsent> WaitlistWhatsAppConsents => Set<WaitlistWhatsAppConsent>();
        public DbSet<GymPassPrice> GymPassPrices => Set<GymPassPrice>();
        public DbSet<StudentRoutine> StudentRoutines => Set<StudentRoutine>();
        public DbSet<GymMembership> GymMemberships => Set<GymMembership>();

        public override int SaveChanges(bool acceptAllChangesOnSuccess)
        {
            ValidateAppendOnlyHistory();
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }

        public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
        {
            ValidateAppendOnlyHistory();
            return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }

        private void ValidateAppendOnlyHistory()
        {
            if (ChangeTracker.Entries<ReceptionDayPass>().Any(e => e.State is EntityState.Modified or EntityState.Deleted))
                throw new InvalidOperationException("Day pass receipts are immutable.");
            ChangeTracker.DetectChanges();
            if (ChangeTracker.Entries<GymSubscriptionEntry>().Any(e => e.State is EntityState.Modified or EntityState.Deleted))
                throw new InvalidOperationException("Subscription history is immutable.");
            if (ChangeTracker.Entries<ReceptionAttempt>().Any(e => e.State is EntityState.Modified or EntityState.Deleted))
                throw new InvalidOperationException("Reception history is immutable.");
            if (ChangeTracker.Entries<ReceptionPaymentLink>().Any(e => e.State is EntityState.Modified or EntityState.Deleted))
                throw new InvalidOperationException("Reception payment attribution is immutable.");
            if (ChangeTracker.Entries<StudentMovement>().Any(e => e.State is EntityState.Modified or EntityState.Deleted))
                throw new InvalidOperationException("Student movement history is immutable.");
            if (ChangeTracker.Entries<CashClosing>().Any(e => e.State is EntityState.Modified or EntityState.Deleted) ||
                ChangeTracker.Entries<CashClosingMethod>().Any(e => e.State is EntityState.Modified or EntityState.Deleted))
                throw new InvalidOperationException("Cash closing history is immutable.");
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            GymLogoConfiguration.Configure(modelBuilder, Database.IsSqlServer());
            PaymentConfiguration.Configure(modelBuilder);
            CashClosingConfiguration.Configure(modelBuilder);
            InboxNotificationConfiguration.Configure(modelBuilder);
            FeeReminderConsentConfiguration.Configure(modelBuilder);
            FeeReminderSimulationConfiguration.Configure(modelBuilder);
            FeeReminderScheduleConfiguration.Configure(modelBuilder);
            GymTrialRequestConfiguration.Configure(modelBuilder);
            ReceptionConfiguration.Configure(modelBuilder);
            GymClassSessionConfiguration.Configure(modelBuilder);
            ClassBookingConfiguration.Configure(modelBuilder);
            ClassAttendanceConfiguration.Configure(modelBuilder);
            StudentMovementConfiguration.Configure(modelBuilder);
            ClassWaitlistEntryConfiguration.Configure(modelBuilder);
            ClassWaitlistHoldConfiguration.Configure(modelBuilder);
            ClassWaitlistNoticeConfiguration.Configure(modelBuilder);
            WaitlistWhatsAppConsentConfiguration.Configure(modelBuilder, Database.IsSqlServer());
            GymSubscriptionConfiguration.Configure(modelBuilder);
            GymPlanConfiguration.Configure(modelBuilder);
            modelBuilder.Entity<AccountSession>(session =>
            {
                session.ToTable("AccountSessions");
                session.HasKey(row => row.Id);
                session.Property(row => row.AccountId).HasMaxLength(450);
                session.Property(row => row.StampBinding).HasMaxLength(64).IsUnicode(false);
                session.HasIndex(row => new { row.AccountId, row.CreatedAtUtc });
                session.HasOne<IdentityAccount>().WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Restrict);
            });
            modelBuilder.Entity<StudentTrainerAssignment>(assignment =>
            {
                assignment.ToTable("StudentTrainerAssignments");
                assignment.HasKey(row => new { row.GymId, row.StudentId });
                assignment.Property(row => row.TrainerAccountId).HasMaxLength(450);
                assignment.HasOne<Student>().WithMany().HasForeignKey(row => new { row.GymId, row.StudentId })
                    .HasPrincipalKey(student => new { student.GymId, student.Id }).OnDelete(DeleteBehavior.Restrict);
                assignment.HasOne<GymMembership>().WithMany().HasForeignKey(row => new { AccountId = row.TrainerAccountId, row.GymId })
                    .OnDelete(DeleteBehavior.Restrict);
            });
            modelBuilder.Entity<GymSetupProgress>(progress =>
            {
                progress.ToTable("GymSetupProgress", table => table.HasCheckConstraint("CK_GymSetupProgress_Step",
                    "[Step] IN ('Profile', 'Plans', 'Payments', 'Review', 'Completed')"));
                progress.HasKey(row => row.GymId);
                progress.Property(row => row.GymId).ValueGeneratedNever();
                progress.Property(row => row.Step).HasMaxLength(16).IsRequired();
                progress.HasOne<Gym>().WithOne().HasForeignKey<GymSetupProgress>(row => row.GymId).OnDelete(DeleteBehavior.Restrict);
            });
            StudentRoutineConfiguration.Configure(modelBuilder);
            modelBuilder.Entity<RoutineAiSuggestion>(suggestion =>
            {
                suggestion.ToTable("RoutineAiSuggestions", table =>
                {
                    table.HasCheckConstraint("CK_RoutineAiSuggestions_State",
                        "([State] = 1 AND [ResolvedAt] IS NULL AND [AppliedRoutineRevision] IS NULL) OR " +
                        "([State] = 2 AND [ResolvedAt] IS NOT NULL AND [AppliedRoutineRevision] IS NOT NULL) OR " +
                        "([State] = 3 AND [ResolvedAt] IS NOT NULL AND [AppliedRoutineRevision] IS NULL)");
                    table.HasCheckConstraint("CK_RoutineAiSuggestions_Tokens",
                        "([InputTokens] IS NULL OR [InputTokens] >= 0) AND ([OutputTokens] IS NULL OR [OutputTokens] >= 0)");
                });
                suggestion.HasKey(s => s.Id);
                suggestion.Property(s => s.RequestedById).HasMaxLength(450).IsRequired();
                suggestion.Property(s => s.BriefJson).IsRequired();
                suggestion.Property(s => s.DraftJson).IsRequired();
                suggestion.Property(s => s.Generator).HasMaxLength(32).IsRequired();
                suggestion.Property(s => s.Model).HasMaxLength(200);
                suggestion.HasIndex(s => new { s.GymId, s.StudentId, s.CreatedAt });
                suggestion.HasOne<Student>().WithMany().HasForeignKey(s => new { s.GymId, s.StudentId })
                    .HasPrincipalKey(s => new { s.GymId, s.Id }).OnDelete(DeleteBehavior.Restrict);
                suggestion.HasOne<GymMembership>().WithMany().HasForeignKey(s => new { AccountId = s.RequestedById, s.GymId })
                    .OnDelete(DeleteBehavior.Restrict);
            });
            VideoLibraryConfiguration.Configure(modelBuilder);
            modelBuilder.Entity<IdentityAccount>(account =>
            {
                account.Property(a => a.Email).IsRequired();
                account.Property(a => a.DisplayName).HasMaxLength(100);
                account.Property(a => a.FirstName).HasMaxLength(100).IsRequired().HasDefaultValue(string.Empty);
                account.Property(a => a.LastName).HasMaxLength(100).IsRequired().HasDefaultValue(string.Empty);
                account.Property(a => a.NormalizedEmail).IsRequired();
                account.Property(a => a.IsEnabled).HasDefaultValue(true);
                account.Property(a => a.Role).HasConversion<string>().HasMaxLength(16).IsRequired();
                account.HasOne<Gym>().WithMany().HasForeignKey(a => a.GymId)
                    .OnDelete(DeleteBehavior.Restrict);
                account.HasIndex(a => a.NormalizedEmail).IsUnique().HasDatabaseName("EmailIndex");
            });

            modelBuilder.Entity<Gym>(gym =>
            {
                gym.ToTable("Gimnasios");
                gym.Property(g => g.Name).HasColumnName("Nombre").HasMaxLength(200).IsRequired();
                gym.Property(g => g.IsEnabled).HasDefaultValue(true);
                gym.Property(g => g.DisplayName).HasMaxLength(120);
                gym.Property(g => g.Address).HasMaxLength(240);
                gym.Property(g => g.Phone).HasMaxLength(40);
                gym.Property(g => g.ContactEmail).HasMaxLength(254);
            });

            modelBuilder.Entity<GymMembership>(membership =>
            {
                // Keep the 450-character Identity key plus gym discriminator out of a clustered key.
                membership.HasKey(m => new { m.AccountId, m.GymId }).IsClustered(false);
                membership.Property(m => m.AccountId).HasMaxLength(450);
                membership.Property(m => m.Role).HasConversion<string>().HasMaxLength(16).IsRequired();
                membership.Property(m => m.Revision).IsConcurrencyToken().ValueGeneratedNever();
                membership.HasOne<IdentityAccount>().WithMany().HasForeignKey(m => m.AccountId)
                    .OnDelete(DeleteBehavior.Restrict);
                membership.HasOne<Gym>().WithMany().HasForeignKey(m => m.GymId)
                    .OnDelete(DeleteBehavior.Restrict);
                membership.ToTable("GymMemberships", table =>
                {
                    table.HasCheckConstraint("CK_GymMemberships_Role", "[Role] IN ('GymAdmin', 'Trainer', 'Student')");
                    table.HasCheckConstraint("CK_GymMemberships_Gym", "[GymId] > 0");
                    table.HasCheckConstraint("CK_GymMemberships_Revision", "[Revision] <> '00000000-0000-0000-0000-000000000000'");
                    table.HasCheckConstraint("CK_GymMemberships_StudentSuspension",
                        "[StudentAccessSuspended] = 0 OR ([IsEnabled] = 0 AND [Role] = 'Student')");
                });
            });

            modelBuilder.Entity<Student>(student =>
            {
                student.ToTable("Alumnos");
                student.Property(s => s.GymId).HasColumnName("GimnasioId");
                student.Property(s => s.FirstName).HasColumnName("Nombre");
                student.Property(s => s.LastName).HasColumnName("Apellido");
                student.Property(s => s.IsActive).HasColumnName("Activo").IsRequired().HasDefaultValue(true);
                student.Property(s => s.Email).HasMaxLength(320).IsRequired();
                student.Property(s => s.AccountId).IsConcurrencyToken();
                student.HasOne<IdentityAccount>().WithMany().HasForeignKey(s => s.AccountId).OnDelete(DeleteBehavior.Restrict);
                student.HasIndex(s => new { s.GymId, s.AccountId }).IsUnique().HasFilter("[AccountId] IS NOT NULL");
                student.Property(s => s.DniLookup).HasMaxLength(64).IsUnicode(false);
                student.HasIndex(s => new { s.GymId, s.DniLookup }).IsUnique().HasFilter("[DniLookup] IS NOT NULL");
                student.HasOne<Gym>().WithMany().HasForeignKey(s => s.GymId)
                    .OnDelete(DeleteBehavior.Restrict);
                student.HasIndex(s => new { s.GymId, s.Email }).IsUnique().HasDatabaseName("IX_Alumnos_GimnasioId_Email");
            });
            modelBuilder.Entity<GymProvisioningRecord>(request =>
            {
                request.ToTable("ProvisioningRequests");
                request.HasKey(r => r.IdempotencyKey);
                request.Property(r => r.IdempotencyKey).HasColumnName("Key").HasMaxLength(128);
                request.Property(r => r.InitialAdminAccountId).HasColumnName("AccountId");
                request.HasIndex(r => r.GymId).IsUnique();
                request.HasOne<Gym>().WithMany().HasForeignKey(r => r.GymId).OnDelete(DeleteBehavior.Restrict);
                request.HasOne<IdentityAccount>().WithMany().HasForeignKey(r => r.InitialAdminAccountId).OnDelete(DeleteBehavior.Restrict);
            });
            modelBuilder.Entity<ActivationInvitation>(invite =>
            {
                invite.HasKey(i => i.Id);
                invite.Property(i => i.ExpectedRole).HasConversion<string>().HasMaxLength(16).HasDefaultValue(AccountRole.GymAdmin);
                invite.ToTable("ActivationInvitations", table => table.HasCheckConstraint("CK_ActivationInvitations_ExpectedRole",
                    "[ExpectedRole] IN ('GymAdmin', 'Trainer', 'Student')"));
                invite.Property(i => i.TokenHash).HasMaxLength(64).IsRequired();
                invite.HasIndex(i => i.TokenHash).IsUnique();
                invite.HasIndex(i => new { i.GymId, i.AccountId });
                invite.HasOne<Gym>().WithMany().HasForeignKey(i => i.GymId).OnDelete(DeleteBehavior.Restrict);
                invite.HasOne<IdentityAccount>().WithMany().HasForeignKey(i => i.AccountId).OnDelete(DeleteBehavior.Restrict);
            });
            modelBuilder.Entity<ActivationOutbox>(outbox =>
            {
                outbox.HasKey(o => o.Id);
                outbox.Property(o => o.ProtectedToken).IsRequired();
                outbox.HasIndex(o => o.InvitationId).IsUnique();
                outbox.HasIndex(o => new { o.NextAttemptAt, o.LeaseExpiresAt });
                outbox.HasOne<ActivationInvitation>().WithMany().HasForeignKey(o => o.InvitationId)
                    .OnDelete(DeleteBehavior.Restrict);
            });
            modelBuilder.Entity<PasswordRecoveryOutbox>(outbox =>
            {
                outbox.HasKey(o => o.Id);
                outbox.Property(o => o.Role).HasConversion<string>().HasMaxLength(16);
                outbox.Property(o => o.StampBinding).HasMaxLength(64).IsRequired();
                outbox.Property(o => o.ProtectedPayload).IsRequired();
                outbox.HasIndex(o => new { o.AccountId, o.SentAt, o.ExpiresAt });
                outbox.HasIndex(o => new { o.NextAttemptAt, o.LeaseExpiresAt });
                outbox.HasOne<IdentityAccount>().WithMany().HasForeignKey(o => o.AccountId).OnDelete(DeleteBehavior.Restrict);
                outbox.HasOne<Gym>().WithMany().HasForeignKey(o => o.GymId).OnDelete(DeleteBehavior.Restrict);
            });
            modelBuilder.Entity<TenantInvitationRequest>(request =>
            {
                request.HasKey(r => new { r.GymId, r.Key });
                request.Property(r => r.Key).HasMaxLength(128);
                request.Property(r => r.NormalizedEmail).HasMaxLength(256).IsRequired();
                request.Property(r => r.Role).HasConversion<string>().HasMaxLength(16);
                request.HasOne<Gym>().WithMany().HasForeignKey(r => r.GymId).OnDelete(DeleteBehavior.Restrict);
                request.HasOne<IdentityAccount>().WithMany().HasForeignKey(r => r.AccountId).OnDelete(DeleteBehavior.Restrict);
                request.HasOne<Student>().WithMany().HasForeignKey(r => r.StudentId).OnDelete(DeleteBehavior.Restrict);
                request.ToTable("TenantInvitationRequests", table => table.HasCheckConstraint("CK_TenantInvitationRequests_Target",
                    "([Role] = 'Trainer' AND [StudentId] IS NULL) OR ([Role] = 'Student' AND [StudentId] > 0 AND [StudentId] IS NOT NULL)"));
            });
        }
    }
}
