using DAL.Repositories.Interfaces;
using DAL.Repositories.Exceptions;
using Entity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using System.Data;

namespace DAL.Repositories.Implementation;

/// <summary>Persists gym creation and manages activation invitations through transactions.</summary>
public sealed partial class ActivationRepository : IActivationRepository
{
    private static readonly TimeZoneInfo StudentBusinessZone = TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");

    /// <summary>Accepts an invitation for the authenticated person and links only the explicit student record without changing credentials.</summary>
    public async Task<Account?> AcceptMembershipAsync(string accountId, string securityStamp, string tokenHash, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var invitation = await context.ActivationInvitations.AsNoTracking().SingleOrDefaultAsync(i => i.TokenHash == tokenHash &&
            i.AccountId == accountId && i.RequiresOwnershipAcceptance && i.ConsumedAt == null && i.RevokedAt == null && i.ExpiresAt > now.UtcDateTime, cancellationToken);
        if (invitation is null || await TenantAccountLock.AcquireAsync(context, invitation.GymId, cancellationToken) != 1) return null;
        var user = await context.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == accountId && u.IsEnabled && u.EmailConfirmed &&
            u.PasswordHash != null && u.SecurityStamp == securityStamp, cancellationToken);
        if (user is null || !string.Equals(user.SecurityStamp, securityStamp, StringComparison.Ordinal) ||
            !await AdmissionGyms(invitation).AnyAsync(cancellationToken)) return null;
        // Platform administrators never operate inside a gym, so they cannot accept tenant memberships.
        if (user.IsPlatformAdministrator) throw new PlatformAccountMembershipException();
        var membership = await context.GymMemberships.SingleOrDefaultAsync(m => m.AccountId == accountId && m.GymId == invitation.GymId &&
            m.Role == invitation.ExpectedRole && !m.IsAccepted && !m.IsEnabled && !m.IsBlocked && !m.StudentAccessSuspended, cancellationToken);
        if (membership is null) return null;
        var request = await context.TenantInvitationRequests.AsNoTracking().Where(r => r.GymId == invitation.GymId && r.AccountId == accountId &&
            r.Role == invitation.ExpectedRole && r.NormalizedEmail == user.NormalizedEmail).OrderBy(r => r.Key).FirstOrDefaultAsync(cancellationToken);
        if (invitation.ExpectedRole == AccountRole.GymAdmin)
        {
            if (!await context.ProvisioningRequests.AnyAsync(r => r.GymId == invitation.GymId && r.InitialAdminAccountId == accountId, cancellationToken)) return null;
        }
        else if (request is null) return null;
        var claimed = await context.ActivationInvitations.Where(i => i.Id == invitation.Id && i.ConsumedAt == null && i.RevokedAt == null && i.ExpiresAt > now.UtcDateTime)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.ConsumedAt, now.UtcDateTime), cancellationToken);
        if (claimed != 1) return null;
        if (invitation.ExpectedRole == AccountRole.Student)
        {
            if (request?.StudentId is not int studentId) return null;
            var linked = await context.Alumnos.Where(s => s.Id == studentId && s.GymId == invitation.GymId && s.IsActive && s.AccountId == null)
                .ExecuteUpdateAsync(s => s.SetProperty(s => s.AccountId, accountId), cancellationToken);
            if (linked != 1) return null;
        }
        membership.IsAccepted = true;
        membership.IsEnabled = true;
        membership.Revision = Guid.NewGuid();
        await context.SaveChangesAsync(cancellationToken);
        await context.ActivationOutbox.Where(o => o.InvitationId == invitation.Id).ExecuteUpdateAsync(s =>
            s.SetProperty(o => o.ProtectedToken, string.Empty).SetProperty(o => o.NextAttemptAt, (DateTime?)null)
                .SetProperty(o => o.LeaseOwner, (Guid?)null).SetProperty(o => o.LeaseExpiresAt, (DateTime?)null), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new Account(accountId, invitation.GymId, user.Email!, membership.Role);
    }

    private readonly StaticXDbContext context;
    private readonly UserManager<IdentityAccount> users;

    /// <summary>Allows only the first documented administrator admission in a gym that is still pending.</summary>
    private IQueryable<Gym> AdmissionGyms(ActivationInvitation invitation) => context.Gimnasios.Where(g => g.Id == invitation.GymId &&
        (g.IsEnabled || invitation.ExpectedRole == AccountRole.GymAdmin &&
            context.Set<GymSubscription>().Any(s => s.GymId == g.Id && s.StartedAtUtc == null) &&
            context.ProvisioningRequests.Any(r => r.GymId == g.Id && r.InitialAdminAccountId == invitation.AccountId)));

    /// <summary>Receives the transactional context and Identity account manager.</summary>
    public ActivationRepository(StaticXDbContext context, UserManager<IdentityAccount> users)
    {
        this.context = context;
        this.users = users;
    }

    /// <summary>Selects pending accounts with documented provenance and an explicit student record link when applicable.</summary>
    private IQueryable<IdentityAccount> PendingTargets(int gymId, AccountRole role, bool requireActive) => context.Users.Where(u =>
        (!requireActive || u.IsEnabled) &&
        (!u.EmailConfirmed && u.PasswordHash == null || u.EmailConfirmed && u.PasswordHash != null &&
            context.ActivationInvitations.Any(i => i.AccountId == u.Id && i.GymId == gymId && i.ExpectedRole == role && i.RequiresOwnershipAcceptance)) &&
        context.GymMemberships.Any(m => m.AccountId == u.Id && m.GymId == gymId && m.Role == role && !m.IsAccepted && !m.IsEnabled &&
            (!requireActive || !m.StudentAccessSuspended && !m.IsBlocked)) &&
        (role == AccountRole.GymAdmin
            ? context.ProvisioningRequests.Any(r => r.GymId == gymId && r.InitialAdminAccountId == u.Id)
            : (role == AccountRole.Trainer || role == AccountRole.Student) &&
                context.TenantInvitationRequests.Any(r => r.GymId == gymId && r.AccountId == u.Id && r.Role == role &&
                    r.NormalizedEmail == u.NormalizedEmail && (role == AccountRole.Trainer ||
                        context.Alumnos.Any(s => s.Id == r.StudentId && s.GymId == gymId &&
                            (s.AccountId == u.Id || s.AccountId == null && u.EmailConfirmed && u.PasswordHash != null) && (!requireActive || s.IsActive))))));

    /// <summary>Gets issuance history with the immutable queued timestamp independently of delivery or validity.</summary>
    private IQueryable<InvitationLifecycleItem> History(int gymId, string accountId, AccountRole role) =>
        from i in context.ActivationInvitations.AsNoTracking()
        join o in context.ActivationOutbox.AsNoTracking() on i.Id equals o.InvitationId
        where i.GymId == gymId && i.AccountId == accountId && i.ExpectedRole == role
        select new InvitationLifecycleItem(i.AccountId, string.Empty, role, o.CreatedAt, i.ExpiresAt, i.RevokedAt);

    /// <summary>Queries a page of each pending account's latest delivery while preserving canceled and expired states.</summary>
    public async Task<DAL.Repositories.Models.InvitationLifecyclePage> ListInvitationsAsync(int gymId, AccountRole role, int offset,
        int pageSize, CancellationToken cancellationToken)
    {
        if (gymId <= 0 || offset is < 0 or > 100000 || pageSize is < 1 or > 100) throw new ArgumentException("Invalid invitation page.");
        var query = from u in PendingTargets(gymId, role, false).AsNoTracking()
                    join i in context.ActivationInvitations.AsNoTracking() on u.Id equals i.AccountId
                    join o in context.ActivationOutbox.AsNoTracking() on i.Id equals o.InvitationId
                    where i.GymId == gymId && i.ExpectedRole == role && i.ConsumedAt == null &&
                        o.Id == (from last in context.ActivationOutbox
                                 join invitation in context.ActivationInvitations on last.InvitationId equals invitation.Id
                                 where invitation.GymId == gymId && invitation.AccountId == u.Id && invitation.ExpectedRole == role
                                 orderby last.CreatedAt descending, last.Id descending
                                 select last.Id).FirstOrDefault()
                    select new { u.Id, u.Email, o.CreatedAt, i.ExpiresAt, i.RevokedAt };
        var count = await query.CountAsync(cancellationToken);
        var items = await query.OrderBy(i => i.Id).Skip(offset).Take(pageSize)
            .Select(i => new InvitationLifecycleItem(i.Id, i.Email!, role, i.CreatedAt, i.ExpiresAt, i.RevokedAt)).ToListAsync(cancellationToken);
        return new DAL.Repositories.Models.InvitationLifecyclePage(items, count);
    }

    /// <summary>Requires one hour since the latest historical queueing, including canceled, sent or expired deliveries.</summary>
    private async Task RequireResendIntervalAsync(int gymId, string accountId, AccountRole role, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var last = await (from i in context.ActivationInvitations
                          join o in context.ActivationOutbox on i.Id equals o.InvitationId
                          where i.GymId == gymId && i.AccountId == accountId && i.ExpectedRole == role
                          select (DateTime?)o.CreatedAt).MaxAsync(cancellationToken);
        if (last is null) throw new ProvisioningConflictException();
        if (last.Value > now.UtcDateTime.AddHours(-1)) throw new DAL.Repositories.Models.InvitationCooldownException();
    }

    /// <summary>Revokes unconsumed links and removes secrets and leases without deleting issuance history.</summary>
    private async Task RevokePendingAsync(int gymId, string accountId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var ids = context.ActivationInvitations.Where(i => i.GymId == gymId && i.AccountId == accountId && i.ConsumedAt == null).Select(i => i.Id);
        await context.ActivationInvitations.Where(i => i.GymId == gymId && i.AccountId == accountId && i.ConsumedAt == null && i.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.RevokedAt, now.UtcDateTime), cancellationToken);
        await context.ActivationOutbox.Where(o => ids.Contains(o.InvitationId))
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.ProtectedToken, string.Empty).SetProperty(o => o.NextAttemptAt, (DateTime?)null)
                .SetProperty(o => o.LeaseOwner, (Guid?)null).SetProperty(o => o.LeaseExpiresAt, (DateTime?)null), cancellationToken);
    }

    /// <summary>Cancels idempotently under the same lock used by activation and resend.</summary>
    public async Task<bool> CancelInvitationAsync(int gymId, string accountId, AccountRole role, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        if (await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken) != 1 ||
            !await PendingTargets(gymId, role, false).AnyAsync(u => u.Id == accountId, cancellationToken) ||
            !await History(gymId, accountId, role).AnyAsync(cancellationToken)) return false;
        await RevokePendingAsync(gymId, accountId, now, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Replaces a documented invitation under the gym lock and enforces the interval before writing.</summary>
    public async Task<bool> ResendInvitationAsync(int gymId, string accountId, AccountRole role, string tokenHash, Guid invitationId,
        string protectedToken, DateTimeOffset now, DateTimeOffset expiresAt, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        if (await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken) != 1 ||
            !await PendingTargets(gymId, role, true).AnyAsync(u => u.Id == accountId, cancellationToken) ||
            !await History(gymId, accountId, role).AnyAsync(cancellationToken)) return false;
        await RequireResendIntervalAsync(gymId, accountId, role, now, cancellationToken);
        await RevokePendingAsync(gymId, accountId, now, cancellationToken);
        context.ActivationInvitations.Add(new ActivationInvitation
        {
            Id = invitationId,
            GymId = gymId,
            AccountId = accountId,
            ExpectedRole = role,
            TokenHash = tokenHash,
            ExpiresAt = expiresAt.UtcDateTime,
            RequiresOwnershipAcceptance = await context.Users.AnyAsync(u => u.Id == accountId && u.EmailConfirmed && u.PasswordHash != null, cancellationToken)
        });
        context.ActivationOutbox.Add(new ActivationOutbox
        { Id = Guid.NewGuid(), InvitationId = invitationId, ProtectedToken = protectedToken, CreatedAt = now.UtcDateTime, NextAttemptAt = now.UtcDateTime });
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Creates or reissues an invitation with request auditing and an explicit link while serializing gym writers.</summary>
    public Task<Account?> InviteAsync(int gymId, string key, string email, AccountRole role, int? studentId, string tokenHash,
        Guid invitationId, string protectedToken, DateTimeOffset now, DateTimeOffset expiresAt, CancellationToken cancellationToken) =>
        InviteCoreAsync(gymId, key, email, role, studentId, tokenHash, invitationId, protectedToken, now, expiresAt, cancellationToken);

    /// <summary>Creates an invitation that may also create a new Student ficha or name a new person, all in one gym-serialized transaction.</summary>
    public Task<Account?> InviteAsync(int gymId, string key, string email, AccountRole role, int? studentId, string? firstName, string? lastName, string? dniLookup,
        string tokenHash, Guid invitationId, string protectedToken, DateTimeOffset now, DateTimeOffset expiresAt, CancellationToken cancellationToken) =>
        InviteCoreAsync(gymId, key, email, role, studentId, tokenHash, invitationId, protectedToken, now, expiresAt, cancellationToken,
            firstName: firstName, lastName: lastName, dniLookup: dniLookup);

    /// <summary>Invites an existing same-gym Student ficha for the live selected trainer, revalidated inside the gym lock.</summary>
    public Task<Account?> InviteStudentAsTrainerAsync(int gymId, TrainerStudentScope trainer, string key, string email, int studentId, string tokenHash,
        Guid invitationId, string protectedToken, DateTimeOffset now, DateTimeOffset expiresAt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(trainer);
        return InviteCoreAsync(gymId, key, email, AccountRole.Student, studentId, tokenHash, invitationId, protectedToken, now, expiresAt,
            cancellationToken, trainer: trainer);
    }

    /// <summary>Persists a single invitation and rechecks bulk authority and recipient inside the gym lock.</summary>
    private async Task<Account?> InviteCoreAsync(int gymId, string key, string email, AccountRole role, int? studentId, string tokenHash,
        Guid invitationId, string protectedToken, DateTimeOffset now, DateTimeOffset expiresAt, CancellationToken cancellationToken,
        string? bulkActor = null, Guid bulkRevision = default, string? firstName = null, string? lastName = null,
        TrainerStudentScope? trainer = null, string? dniLookup = null)
    {
        var hasName = !string.IsNullOrWhiteSpace(firstName) && !string.IsNullOrWhiteSpace(lastName);
        var createsStudent = role == AccountRole.Student && studentId is null && hasName && bulkActor is null;
        if (gymId <= 0 || !(role == AccountRole.Trainer || role == AccountRole.Student) ||
            (role == AccountRole.Student ? !createsStudent && studentId is null or <= 0 : studentId is not null) ||
            (role == AccountRole.Trainer && firstName is not null && !hasName))
            throw new ArgumentException("Invalid invitation target.");
        await using var transaction = bulkActor is null
            ? await context.Database.BeginTransactionAsync(cancellationToken)
            : await context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
        if (await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken) != 1) return null;
        if (bulkActor is not null && !await BulkInvitationGym(gymId, bulkActor, bulkRevision).AnyAsync(cancellationToken))
            throw new UnauthorizedAccessException();
        var normalized = users.NormalizeEmail(email);
        if (!await context.Gimnasios.AnyAsync(g => g.Id == gymId && g.IsEnabled, cancellationToken)) return null;
        if (string.IsNullOrEmpty(normalized) || normalized.Length > 256)
            throw new ArgumentException("Invalid normalized invitation email.");
        var previous = await context.TenantInvitationRequests.AsNoTracking()
            .SingleOrDefaultAsync(r => r.GymId == gymId && r.Key == key, cancellationToken);
        if (previous is not null)
        {
            if (previous.NormalizedEmail != normalized || previous.Role != role ||
                (createsStudent ? previous.StudentId is null : previous.StudentId != studentId))
                throw new ProvisioningConflictException();
            return new Account(previous.AccountId, previous.GymId, previous.NormalizedEmail, previous.Role);
        }

        Student? student = null;
        if (createsStudent)
        {
            // The ficha, pending membership, request snapshot and outbox commit together or not at all.
            var fichaEmail = email.Trim().ToUpperInvariant();
            if (await context.Alumnos.AnyAsync(s => s.GymId == gymId && s.Email == fichaEmail && s.DeletedAt == null, cancellationToken))
                throw new DuplicateStudentEmailException();
            if (dniLookup is not null && await context.Alumnos.AnyAsync(s => s.GymId == gymId && s.DniLookup == dniLookup && s.DeletedAt == null, cancellationToken))
                throw new DuplicateStudentDniException();
            student = new Student { GymId = gymId, IsActive = true, FirstName = firstName!.Trim(), LastName = lastName!.Trim(), Email = fichaEmail,
                DniLookup = dniLookup };
            context.Alumnos.Add(student);
            var utc = now.ToUniversalTime();
            context.Set<StudentMovement>().Add(new StudentMovement { Student = student, GymId = gymId, Kind = StudentMovementKind.Registration,
                OccurredAt = utc, BusinessDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utc, StudentBusinessZone).DateTime) });
            try
            {
                await context.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException exception) when (StudentRepository.IsStudentEmailDuplicate(exception))
            {
                // A concurrent writer created the same ficha email after the pre-check: report a conflict, not a server error.
                throw new DuplicateStudentEmailException();
            }
            studentId = student.Id;
        }
        else if (studentId is int selectedId)
        {
            // A trainer may invite any same-gym ficha while its selected Trainer membership stays live.
            student = await TrainerCoachingScope.Apply(context, context.Alumnos, gymId, trainer)
                .SingleOrDefaultAsync(s => s.Id == selectedId && s.DeletedAt == null, cancellationToken);
            if (student is null) return null;
            if (!student.IsActive) throw new ProvisioningConflictException();
            if (bulkActor is not null && (student.AccountId is not null || student.Email.Trim() != email ||
                await context.TenantInvitationRequests.AnyAsync(r => r.GymId == gymId && r.StudentId == selectedId, cancellationToken)))
                throw new ProvisioningConflictException();
        }
        var account = await context.Users.SingleOrDefaultAsync(u => u.NormalizedEmail == normalized, cancellationToken);
        if (account is null)
        {
            if (student?.AccountId is not null) throw new ProvisioningConflictException();
            var id = Guid.NewGuid().ToString("N");
            account = new IdentityAccount { Id = id, UserName = id, Email = email, GymId = gymId, Role = role,
                FirstName = hasName ? firstName!.Trim() : string.Empty, LastName = hasName ? lastName!.Trim() : string.Empty };
            if (!(await users.CreateAsync(account)).Succeeded) throw new ProvisioningConflictException();
            context.GymMemberships.Add(new GymMembership { AccountId = id, GymId = gymId, Role = role });
            if (student is not null)
            {
                // Pair the invitation claim with the unlinked writer's AccountId concurrency check.
                // The active predicate is rechecked in the write, not just the earlier selection.
                var linked = await context.Alumnos.Where(s => s.Id == studentId && s.GymId == gymId && s.IsActive && s.AccountId == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(s => s.AccountId, id), cancellationToken);
                if (linked != 1) throw new ProvisioningConflictException();
                await context.Entry(student).ReloadAsync(cancellationToken);
            }
        }
        else
        {
            if (account.IsPlatformAdministrator) throw new PlatformAccountMembershipException();
            if (!account.IsEnabled || student?.AccountId is string linked && linked != account.Id)
                throw new ProvisioningConflictException();
            var membership = await context.GymMemberships.SingleOrDefaultAsync(m => m.AccountId == account.Id && m.GymId == gymId, cancellationToken);
            if (membership is null)
            {
                if (!account.EmailConfirmed || account.PasswordHash is null || student?.AccountId is not null) throw new ProvisioningConflictException();
                // Email identifies the recipient only. This pending request confers no access;
                // the existing person must authenticate and explicitly accept the bound invitation.
                context.GymMemberships.Add(new GymMembership { AccountId = account.Id, GymId = gymId, Role = role });
            }
            else
            {
                if (membership.Role != role || membership.IsAccepted || membership.IsEnabled || membership.IsBlocked || membership.StudentAccessSuspended ||
                    !await context.TenantInvitationRequests.AsNoTracking().AnyAsync(r => r.GymId == gymId && r.AccountId == account.Id &&
                        r.Role == role && r.StudentId == studentId && r.NormalizedEmail == normalized, cancellationToken)) throw new ProvisioningConflictException();
                await RequireResendIntervalAsync(gymId, account.Id, role, now, cancellationToken);
                await RevokePendingAsync(gymId, account.Id, now, cancellationToken);
            }
        }
        context.TenantInvitationRequests.Add(new TenantInvitationRequest
        { GymId = gymId, Key = key, NormalizedEmail = normalized, Role = role, StudentId = studentId, AccountId = account.Id });
        context.ActivationInvitations.Add(new ActivationInvitation
        {
            Id = invitationId,
            GymId = gymId,
            AccountId = account.Id,
            ExpectedRole = role,
            TokenHash = tokenHash,
            ExpiresAt = expiresAt.UtcDateTime,
            RequiresOwnershipAcceptance = account.EmailConfirmed && account.PasswordHash != null
        });
        context.ActivationOutbox.Add(new ActivationOutbox
        { Id = Guid.NewGuid(), InvitationId = invitationId, ProtectedToken = protectedToken, CreatedAt = now.UtcDateTime, NextAttemptAt = now.UtcDateTime });
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new Account(account.Id, gymId, account.Email!, role);
    }

    /// <summary>Creates a gym, administrator, invitation and pending delivery in one transaction or validates a prior request with the same key.</summary>
    public async Task<int> ProvisionAsync(string key, string gymName, string email, string tokenHash,
        Guid invitationId, string protectedToken, DateTimeOffset now, DateTimeOffset expiresAt,
        CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var existing = await context.ProvisioningRequests.AsNoTracking()
            .SingleOrDefaultAsync(r => r.IdempotencyKey == key, cancellationToken);
        if (existing is not null)
        {
            return await VerifyExistingAsync(existing, gymName, email, cancellationToken);
        }

        // A registered email is admitted only for an existing client who already administers another gym;
        // that person is assigned directly (approved product decision): no invitation or email, credentials untouched.
        var registered = await context.Users.AsNoTracking()
            .SingleOrDefaultAsync(u => u.NormalizedEmail == users.NormalizeEmail(email), cancellationToken);
        if (registered?.IsPlatformAdministrator == true) throw new PlatformAccountMembershipException();
        if (registered is not null && !await IsExistingGymAdministratorAsync(registered, cancellationToken)) throw new EmailAlreadyRegisteredException();
        var gym = new Gym { Name = gymName, IsEnabled = false };
        context.Gimnasios.Add(gym);
        await context.SaveChangesAsync(cancellationToken);
        if (await TenantAccountLock.AcquireAsync(context, gym.Id, cancellationToken) != 1)
            throw new InvalidOperationException("The target gym is unavailable.");
        var accountToCreate = registered;
        if (accountToCreate is null)
        {
            var personId = Guid.NewGuid().ToString("N");
            accountToCreate = new IdentityAccount { Id = personId, UserName = personId, Email = email, GymId = gym.Id, Role = AccountRole.GymAdmin };
            var creation = await users.CreateAsync(accountToCreate);
            if (!creation.Succeeded)
            {
                // A competing registration of the same email committed after the first check.
                if (creation.Errors.Any(e => e.Code == "DuplicateEmail")) throw new EmailAlreadyRegisteredException();
                throw new InvalidOperationException("Account creation failed.");
            }
        }
        var id = accountToCreate.Id;
        // An existing administrator is admitted at once; only a brand-new person receives an activation invitation.
        var assignedDirectly = registered is not null;
        context.GymMemberships.Add(new GymMembership
        { AccountId = id, GymId = gym.Id, Role = AccountRole.GymAdmin, IsAccepted = assignedDirectly, IsEnabled = assignedDirectly });
        context.ProvisioningRequests.Add(new GymProvisioningRecord { IdempotencyKey = key, GymId = gym.Id, InitialAdminAccountId = id });
        context.Add(new GymSubscription { GymId = gym.Id });
        if (!assignedDirectly)
        {
            context.ActivationInvitations.Add(new ActivationInvitation
            {
                Id = invitationId,
                GymId = gym.Id,
                AccountId = id,
                TokenHash = tokenHash,
                ExpiresAt = expiresAt.UtcDateTime
            });
            context.ActivationOutbox.Add(new ActivationOutbox
            {
                Id = Guid.NewGuid(),
                InvitationId = invitationId,
                ProtectedToken = protectedToken,
                CreatedAt = now.UtcDateTime,
                NextAttemptAt = now.UtcDateTime
            });
        }
        try
        {
            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            await transaction.RollbackAsync(cancellationToken);
            // A competing transaction committed the same key while this transaction was open.
            // Recheck the committed request; do not turn an unrelated unique violation into success.
            var winner = await context.ProvisioningRequests.AsNoTracking()
                .SingleOrDefaultAsync(r => r.IdempotencyKey == key, cancellationToken);
            if (winner is null) throw;
            return await VerifyExistingAsync(winner, gymName, email, cancellationToken);
        }
        return gym.Id;
    }

    /// <summary>Tells whether the provisioned gym's initial administrator was admitted directly, without any invitation.</summary>
    public async Task<bool> IsAdministratorAssignedDirectlyAsync(int gymId, CancellationToken cancellationToken) =>
        await context.ProvisioningRequests.AsNoTracking().AnyAsync(r => r.GymId == gymId &&
            context.GymMemberships.Any(m => m.AccountId == r.InitialAdminAccountId && m.GymId == gymId && m.Role == AccountRole.GymAdmin && m.IsAccepted) &&
            !context.ActivationInvitations.Any(i => i.AccountId == r.InitialAdminAccountId && i.GymId == gymId), cancellationToken);

    /// <summary>Tells whether a confirmed non-platform person already holds an accepted GymAdmin membership in a non-deleted gym.</summary>
    private async Task<bool> IsExistingGymAdministratorAsync(IdentityAccount person, CancellationToken cancellationToken) =>
        !person.IsPlatformAdministrator && person.IsEnabled && person.EmailConfirmed && person.PasswordHash != null &&
        await context.GymMemberships.AnyAsync(m => m.AccountId == person.Id && m.Role == AccountRole.GymAdmin && m.IsAccepted &&
            context.Gimnasios.Any(g => g.Id == m.GymId && g.DeletedAt == null), cancellationToken);

    /// <summary>Checks that the prior key matches the requested gym name, normalized email and administrator role.</summary>
    private async Task<int> VerifyExistingAsync(GymProvisioningRecord existing, string gymName, string email,
        CancellationToken cancellationToken)
    {
        var account = await context.Users.AsNoTracking().SingleAsync(u => u.Id == existing.InitialAdminAccountId, cancellationToken);
        if (!await context.GymMemberships.AnyAsync(m => m.AccountId == account.Id && m.GymId == existing.GymId && m.Role == AccountRole.GymAdmin, cancellationToken) ||
            account.NormalizedEmail != users.NormalizeEmail(email) ||
            await context.Gimnasios.Where(g => g.Id == existing.GymId)
                .Select(g => g.Name).SingleAsync(cancellationToken) != gymName)
            throw new ProvisioningConflictException();
        return existing.GymId;
    }

    /// <summary>Activates credentials and admits the explicit pending membership only when the same transaction commits.</summary>
    public async Task<Account?> ActivateAsync(string tokenHash, string password, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var invitation = await context.ActivationInvitations.AsNoTracking()
            .SingleOrDefaultAsync(i => i.TokenHash == tokenHash && i.ConsumedAt == null && i.RevokedAt == null && i.ExpiresAt > now.UtcDateTime,
                cancellationToken);
        if (invitation is null || invitation.RequiresOwnershipAcceptance)
            return null;
        if (await TenantAccountLock.AcquireAsync(context, invitation.GymId, cancellationToken) != 1) return null;
        var account = await context.Users.SingleOrDefaultAsync(u => u.Id == invitation.AccountId &&
            u.IsEnabled && !u.EmailConfirmed &&
            u.PasswordHash == null, cancellationToken);
        var gymId = invitation.GymId;
        if (account is null || gymId <= 0 || !await AdmissionGyms(invitation).AnyAsync(cancellationToken))
            return null;
        var membership = await context.GymMemberships.SingleOrDefaultAsync(m => m.AccountId == account.Id &&
            m.GymId == gymId && m.Role == invitation.ExpectedRole && !m.IsAccepted && !m.IsEnabled && !m.IsBlocked && !m.StudentAccessSuspended, cancellationToken);
        if (membership is null) return null;
        if (!(invitation.ExpectedRole == AccountRole.GymAdmin || invitation.ExpectedRole == AccountRole.Trainer || invitation.ExpectedRole == AccountRole.Student)) return null;
        if (invitation.ExpectedRole == AccountRole.GymAdmin && !await context.ProvisioningRequests.AnyAsync(r =>
            r.GymId == gymId && r.InitialAdminAccountId == account.Id, cancellationToken)) return null;
        if (invitation.ExpectedRole != AccountRole.GymAdmin && !await context.TenantInvitationRequests.AsNoTracking()
            .AnyAsync(r => r.GymId == gymId && r.AccountId == account.Id && r.Role == invitation.ExpectedRole &&
                r.NormalizedEmail == account.NormalizedEmail && (r.Role == AccountRole.Trainer ||
                    context.Alumnos.Any(s => s.Id == r.StudentId && s.GymId == gymId && s.IsActive && s.AccountId == account.Id)), cancellationToken))
            return null;
        // Conditional SQL claim serializes contenders before Identity writes; rollback restores it on failure.
        var claimed = await context.ActivationInvitations
            .Where(i => i.Id == invitation.Id && i.ConsumedAt == null && i.RevokedAt == null && i.ExpiresAt > now.UtcDateTime)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.ConsumedAt, now.UtcDateTime), cancellationToken);
        if (claimed != 1)
            return null;
        var result = await users.AddPasswordAsync(account, password);
        // A policy-only refusal rolls back the claim, so the invitation stays usable with another password.
        if (PasswordRejectedException.IsPolicyOnly(result)) throw new PasswordRejectedException();
        if (!result.Succeeded)
            return null;
        account.EmailConfirmed = true;
        result = await users.UpdateAsync(account);
        if (!result.Succeeded)
            return null;
        membership.IsAccepted = true;
        membership.IsEnabled = true;
        membership.Revision = Guid.NewGuid();
        await context.SaveChangesAsync(cancellationToken);
        // Delivery secret is no longer needed after a successful claim.
        await context.ActivationOutbox.Where(o => o.InvitationId == invitation.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.ProtectedToken, string.Empty), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new Account(account.Id, gymId, account.Email!, membership.Role);
    }

    /// <summary>Revokes prior invitations for a pending administrator in the specified gym and creates a replacement and delivery in one transaction.</summary>
    public Task<bool> ReissueAsync(int gymId, string accountId, string tokenHash, Guid invitationId,
        string protectedToken, DateTimeOffset now, DateTimeOffset expiresAt, CancellationToken cancellationToken)
        => ResendInvitationAsync(gymId, accountId, AccountRole.GymAdmin, tokenHash, invitationId, protectedToken, now, expiresAt, cancellationToken);
}
