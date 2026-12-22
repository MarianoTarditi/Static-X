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
        public DbSet<GymPassPrice> GymPassPrices => Set<GymPassPrice>();
        public DbSet<StudentRoutine> StudentRoutines => Set<StudentRoutine>();
        public DbSet<GymMembership> GymMemberships => Set<GymMembership>();
        public DbSet<PermissionGroup> PermissionGroups => Set<PermissionGroup>();
        public DbSet<PermissionGroupGrant> PermissionGroupGrants => Set<PermissionGroupGrant>();
        public DbSet<PermissionGroupMember> PermissionGroupMembers => Set<PermissionGroupMember>();
        public DbSet<MembershipPermission> MembershipPermissions => Set<MembershipPermission>();
        public DbSet<PaymentAuditEntry> PaymentAuditEntries => Set<PaymentAuditEntry>();
        public DbSet<SessionAuditEntry> SessionAuditEntries => Set<SessionAuditEntry>();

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
            ChangeTracker.DetectChanges();
            if (ChangeTracker.Entries<GymSubscriptionEntry>().Any(e => e.State is EntityState.Modified or EntityState.Deleted))
                throw new InvalidOperationException("Subscription history is immutable.");
            if (ChangeTracker.Entries<ReceptionAttempt>().Any(e => e.State is EntityState.Modified or EntityState.Deleted))
                throw new InvalidOperationException("Reception history is immutable.");
            if (ChangeTracker.Entries<StudentMovement>().Any(e => e.State is EntityState.Modified or EntityState.Deleted))
                throw new InvalidOperationException("Student movement history is immutable.");
            if (ChangeTracker.Entries<CashClosing>().Any(e => e.State is EntityState.Modified or EntityState.Deleted) ||
                ChangeTracker.Entries<CashClosingMethod>().Any(e => e.State is EntityState.Modified or EntityState.Deleted))
                throw new InvalidOperationException("Cash closing history is immutable.");
            if (ChangeTracker.Entries<PaymentAuditEntry>().Any(e => e.State is EntityState.Modified or EntityState.Deleted) ||
                ChangeTracker.Entries<SessionAuditEntry>().Any(e => e.State is EntityState.Modified or EntityState.Deleted))
                throw new InvalidOperationException("Audit records are append-only.");
        }

        /// <summary>Maps every catalog class to the same provider type its former enum used: names for roles and reception reasons, numbers otherwise.</summary>
        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
        {
            base.ConfigureConventions(configurationBuilder);
            ByName<AccountRole>(configurationBuilder);
            ByName<ReceptionReason>(configurationBuilder);
            ByValue<PaymentMethod>(configurationBuilder);
            ByValue<StudentMovementKind>(configurationBuilder);
            ByValue<PaymentStatus>(configurationBuilder);
            ByValue<StudentRosterAppAccessState>(configurationBuilder);
            ByValue<GymAvailabilityStatus>(configurationBuilder);
            ByValue<PermissionModule>(configurationBuilder);
            ByValue<PermissionAction>(configurationBuilder);
            ByValue<PaymentAuditEvent>(configurationBuilder);
            ByValue<SessionAuditEvent>(configurationBuilder);
            ByValue<LoginFailureReason>(configurationBuilder);
        }

        /// <summary>Stores and translates a catalog by its stable name.</summary>
        private static void ByName<TEnum>(ModelConfigurationBuilder builder) where TEnum : SmartEnum<TEnum>
        {
            builder.Properties<TEnum>().HaveConversion<SmartEnumNameConverter<TEnum>>();
            builder.DefaultTypeMapping<TEnum>().HasConversion<SmartEnumNameConverter<TEnum>>();
        }

        /// <summary>Stores and translates a catalog by its numeric value.</summary>
        private static void ByValue<TEnum>(ModelConfigurationBuilder builder) where TEnum : SmartEnum<TEnum>
        {
            builder.Properties<TEnum>().HaveConversion<SmartEnumValueConverter<TEnum>>();
            builder.DefaultTypeMapping<TEnum>().HasConversion<SmartEnumValueConverter<TEnum>>();
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            GymLogoConfiguration.Configure(modelBuilder, Database.IsSqlServer());
            PaymentConfiguration.Configure(modelBuilder);
            CashClosingConfiguration.Configure(modelBuilder);
            ReceptionConfiguration.Configure(modelBuilder);
            StudentMovementConfiguration.Configure(modelBuilder);
            GymSubscriptionConfiguration.Configure(modelBuilder);
            AccessControlConfiguration.Configure(modelBuilder);
            AuditConfiguration.Configure(modelBuilder);
            modelBuilder.Entity<AccountSession>(session =>
            {
                session.ToTable("AccountSessions");
                session.HasKey(row => row.Id);
                session.Property(row => row.AccountId).HasMaxLength(450);
                session.Property(row => row.StampBinding).HasMaxLength(64).IsUnicode(false);
                session.Property(row => row.DeviceLabel).HasMaxLength(100);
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
            StudentRoutineConfiguration.Configure(modelBuilder);
            modelBuilder.Entity<IdentityAccount>(account =>
            {
                account.Property(a => a.Email).IsRequired();
                account.Property(a => a.FirstName).HasMaxLength(100).IsRequired().HasDefaultValue(string.Empty);
                account.Property(a => a.LastName).HasMaxLength(100).IsRequired().HasDefaultValue(string.Empty);
                account.Property(a => a.NormalizedEmail).IsRequired();
                account.Property(a => a.IsEnabled).HasDefaultValue(true);
                account.Property(a => a.Role).HasMaxLength(16).IsRequired();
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
                membership.Property(m => m.Role).HasMaxLength(16).IsRequired();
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
                student.HasIndex(s => new { s.GymId, s.Email }).IsUnique().HasFilter("[DeletedAt] IS NULL").HasDatabaseName("IX_Alumnos_GimnasioId_Email");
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
                invite.Property(i => i.ExpectedRole).HasMaxLength(16).HasDefaultValue(AccountRole.GymAdmin);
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
                outbox.Property(o => o.Role).HasMaxLength(16);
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
                request.Property(r => r.Role).HasMaxLength(16);
                request.HasOne<Gym>().WithMany().HasForeignKey(r => r.GymId).OnDelete(DeleteBehavior.Restrict);
                request.HasOne<IdentityAccount>().WithMany().HasForeignKey(r => r.AccountId).OnDelete(DeleteBehavior.Restrict);
                request.HasOne<Student>().WithMany().HasForeignKey(r => r.StudentId).OnDelete(DeleteBehavior.Restrict);
                request.ToTable("TenantInvitationRequests", table => table.HasCheckConstraint("CK_TenantInvitationRequests_Target",
                    "([Role] = 'Trainer' AND [StudentId] IS NULL) OR ([Role] = 'Student' AND [StudentId] > 0 AND [StudentId] IS NOT NULL)"));
            });
        }
    }
}
