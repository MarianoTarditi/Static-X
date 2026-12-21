using DAL.Repositories.Interfaces;
using Entity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using System.Data;
using System.Security.Cryptography;
using System.Text;
using DAL.Repositories.Models;
using Microsoft.AspNetCore.DataProtection;
using System.Security.Claims;

namespace DAL.Repositories.Implementation;

/// <summary>Persists accounts, authentication, recovery and trainer access with gym isolation.</summary>
public sealed partial class AccountRepository : IAccountRepository
{
    /// <summary>Queries only accepted and enabled memberships of a confirmed non-platform person in operational gyms.</summary>
    public async Task<IReadOnlyList<MembershipOption>> ListMembershipsAsync(string accountId, CancellationToken cancellationToken)
    {
        return await (from m in context.GymMemberships.AsNoTracking()
                      join g in context.Gimnasios.AsNoTracking() on m.GymId equals g.Id
                      join u in context.Users.AsNoTracking() on m.AccountId equals u.Id
                      where u.Id == accountId && u.IsEnabled && u.EmailConfirmed && !u.IsPlatformAdministrator && m.IsAccepted && m.IsEnabled && !m.IsBlocked && !m.StudentAccessSuspended && g.IsEnabled
                      orderby g.Id
                      select new MembershipOption(g.Id, g.Name, m.Role)).ToArrayAsync(cancellationToken);
    }

    /// <summary>Queries accepted usable memberships of a confirmed non-platform person whose non-deleted gym is disabled, classified by subscription start.</summary>
    public async Task<IReadOnlyList<UnavailableMembershipOption>> ListUnavailableMembershipsAsync(string accountId, CancellationToken cancellationToken)
    {
        var rows = await (from m in context.GymMemberships.AsNoTracking()
                          join g in context.Gimnasios.AsNoTracking() on m.GymId equals g.Id
                          join u in context.Users.AsNoTracking() on m.AccountId equals u.Id
                          where u.Id == accountId && u.IsEnabled && u.EmailConfirmed && !u.IsPlatformAdministrator && m.IsAccepted && m.IsEnabled && !m.IsBlocked && !m.StudentAccessSuspended && !g.IsEnabled && g.DeletedAt == null
                          orderby g.Id
                          select new
                          {
                              g.Id,
                              g.Name,
                              m.Role,
                              Started = context.Set<GymSubscription>().Any(s => s.GymId == g.Id && s.StartedAtUtc != null),
                          }).ToArrayAsync(cancellationToken);
        return rows.Select(r => new UnavailableMembershipOption(r.Id, r.Name, r.Role,
            r.Started ? GymAvailabilityStatus.Suspended : GymAvailabilityStatus.PendingActivation)).ToArray();
    }

    /// <summary>Revalidates the person, original stamp and membership under the mutex before issuing the selected context.</summary>
    public async Task<Account?> SelectMembershipAsync(string accountId, int gymId, string securityStamp, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        if (await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken) != 1) return null;
        var user = await context.Users.SingleOrDefaultAsync(u => u.Id == accountId && u.IsEnabled && u.EmailConfirmed && u.SecurityStamp == securityStamp, cancellationToken);
        if (user is null || !string.Equals(user.SecurityStamp, securityStamp, StringComparison.Ordinal)) return null;
        var session = await FindByIdAsync(gymId, accountId, cancellationToken);
        if (session is null) return null;
        if (!Guid.TryParseExact(signIn.Context.User.FindFirstValue(SessionClaim), "N", out var currentSessionId)) return null;
        var currentSession = await ResolveSessionAsync(user, currentSessionId, cancellationToken);
        if (currentSession is null) return null;
        await transaction.CommitAsync(cancellationToken);
        await IssueSessionAsync(user, session, currentSession);
        return session;
    }

    /// <summary>Issues only person authority, persisted platform authority and the previously revalidated membership context.</summary>
    private Task IssueSessionAsync(IdentityAccount user, Account session, AccountSession loginSession)
    {
        var claims = new List<Claim> { new(SessionClaim, loginSession.Id.ToString("N")) };
        if (session.GymId is int gym && session.Role is AccountRole role && session.MembershipRevision is Guid revision)
        {
            claims.Add(new Claim("gym_id", gym.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            claims.Add(new Claim("membership_revision", revision.ToString("N")));
            claims.Add(new Claim(ClaimTypes.Role, role.ToString()));
        }
        if (user.IsPlatformAdministrator) claims.Add(new Claim(ClaimTypes.Role, nameof(AccountRole.SuperAdmin)));
        return signIn.SignInWithClaimsAsync(user, SessionProperties(loginSession), claims);
    }
    private readonly StaticXDbContext context;
    private readonly UserManager<IdentityAccount> users;
    private readonly SignInManager<IdentityAccount> signIn;
    private readonly IDataProtectionProvider protection;

    /// <summary>Receives the shared context, Identity managers and persistent secret protection.</summary>
    public AccountRepository(StaticXDbContext context, UserManager<IdentityAccount> users,
        SignInManager<IdentityAccount> signIn, IDataProtectionProvider protection)
    {
        this.context = context;
        this.users = users;
        this.signIn = signIn;
        this.protection = protection;
    }

    /// <summary>Queries an ordered page of gym trainers with persisted activation, latest-send and block dates, without credentials.</summary>
    public async Task<DAL.Repositories.Models.TrainerAccountPage> ListTrainersAsync(int gymId, int offset, int pageSize,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gymId);
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        if (pageSize is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(pageSize));
        var query = from m in context.GymMemberships.AsNoTracking()
                    join u in context.Users.AsNoTracking() on m.AccountId equals u.Id
                    where m.GymId == gymId && m.Role == AccountRole.Trainer
                    select new { u.Id, u.Email, u.FirstName, u.LastName, m.IsEnabled, u.EmailConfirmed, m.BlockedAt, m.IsAccepted, m.IsBlocked };
        var count = await query.CountAsync(cancellationToken);
        var invitations = context.ActivationInvitations.AsNoTracking().Where(i => i.GymId == gymId && i.ExpectedRole == AccountRole.Trainer);
        // Activation and latest-send timestamps come from persisted invitation and outbox history of this gym only.
        var rows = await query.OrderBy(u => u.Id).Skip(offset).Take(pageSize)
            .Select(u => new
            {
                u.Id,
                u.Email,
                u.FirstName,
                u.LastName,
                u.IsEnabled,
                u.EmailConfirmed,
                u.BlockedAt,
                u.IsAccepted,
                u.IsBlocked,
                AssignedStudentCount = context.Set<StudentTrainerAssignment>().Count(a => a.GymId == gymId && a.TrainerAccountId == u.Id
                    && context.Alumnos.Any(student => student.GymId == gymId && student.Id == a.StudentId && student.DeletedAt == null)),
                ActivatedAt = invitations.Where(i => i.AccountId == u.Id && i.ConsumedAt != null).Max(i => i.ConsumedAt),
                LastInvitedAt = (from i in invitations
                                 join o in context.ActivationOutbox.AsNoTracking() on i.Id equals o.InvitationId
                                 where i.AccountId == u.Id
                                 select (DateTime?)o.CreatedAt).Max()
            }).ToListAsync(cancellationToken);
        var items = rows.Select(u => new TrainerAccountProjection(u.Id, u.Email!, u.IsEnabled, u.EmailConfirmed, u.ActivatedAt, u.LastInvitedAt, u.BlockedAt, u.FirstName, u.LastName, u.AssignedStudentCount, u.IsAccepted, u.IsBlocked)).ToList();
        return new DAL.Repositories.Models.TrainerAccountPage(items, count);
    }

    /// <summary>Blocks or restores only the Trainer membership, stamping or clearing its UTC block date, without changing person credentials.</summary>
    public async Task<bool> SetTrainerEnabledAsync(int gymId, string accountId, bool enabled, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gymId);
        if (string.IsNullOrWhiteSpace(accountId) || accountId.Length > 450)
            throw new ArgumentException("Invalid account identifier.", nameof(accountId));
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        if (await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken) != 1) return false;
        var membership = await context.GymMemberships.AsNoTracking().SingleOrDefaultAsync(m =>
            m.AccountId == accountId && m.GymId == gymId && m.Role == AccountRole.Trainer, cancellationToken);
        if (membership is null || membership.StudentAccessSuspended || membership.IsEnabled != (membership.IsAccepted && !membership.IsBlocked)) return false;
        if (membership.IsBlocked == enabled)
        {
            var revision = Guid.NewGuid();
            var admitted = enabled && membership.IsAccepted;
            DateTime? blockedAt = enabled ? null : DateTime.UtcNow;
            var updated = await context.GymMemberships.Where(m => m.AccountId == accountId && m.GymId == gymId &&
                    m.Role == AccountRole.Trainer && m.Revision == membership.Revision)
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.IsEnabled, admitted).SetProperty(m => m.IsBlocked, !enabled)
                    .SetProperty(m => m.BlockedAt, blockedAt)
                    .SetProperty(m => m.Revision, revision), cancellationToken);
            if (updated != 1) throw new DbUpdateConcurrencyException("The trainer membership changed concurrently.");
        }
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Creates credentials and their explicit membership in a gym-serialized transaction.</summary>
    public async Task<Account> CreateAsync(int gymId, string email, string password, AccountRole role,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (gymId <= 0 || role is null || role == AccountRole.SuperAdmin)
            throw new ArgumentOutOfRangeException(nameof(role));
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        if (await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken) != 1)
            throw new InvalidOperationException("The target gym is unavailable.");
        var id = Guid.NewGuid().ToString("N");
        var user = new IdentityAccount
        {
            Id = id,
            UserName = id,
            Email = email,
            GymId = gymId,
            Role = role
        };
        var result = await users.CreateAsync(user, password);
        if (!result.Succeeded)
            throw new InvalidOperationException($"Account creation failed: {string.Join(", ", result.Errors.Select(e => e.Code))}");

        var membership = new GymMembership { AccountId = user.Id, GymId = gymId, Role = role, IsEnabled = true, IsAccepted = true };
        context.GymMemberships.Add(membership);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new Account(user.Id, membership.GymId, user.Email!, membership.Role);
    }

    /// <summary>Normalizes global email and projects only the explicit membership role for the requested gym.</summary>
    public async Task<Account?> FindByEmailAsync(int gymId, string email, CancellationToken cancellationToken)
    {
        var normalized = users.NormalizeEmail(email);
        var user = await (from u in context.Users.AsNoTracking()
                          join m in context.GymMemberships.AsNoTracking() on u.Id equals m.AccountId
                          where m.GymId == gymId && u.NormalizedEmail == normalized
                          select new Account(u.Id, m.GymId, u.Email!, m.Role))
            .SingleOrDefaultAsync(cancellationToken);
        return user;
    }

    /// <summary>Projects the confirmed person and only the eligible owned membership for the requested context.</summary>
    public async Task<Account?> FindByIdAsync(int? gymId, string accountId, CancellationToken cancellationToken)
    {
        var user = await context.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == accountId && u.EmailConfirmed && u.IsEnabled, cancellationToken);
        if (user is null) return null;
        if (gymId is null) return new Account(user.Id, null, user.Email!, user.IsPlatformAdministrator ? AccountRole.SuperAdmin : null)
        { IsPlatformAdministrator = user.IsPlatformAdministrator };
        // Platform administrators never hold tenant authority; their persisted memberships are ignored.
        if (user.IsPlatformAdministrator) return null;
        var membership = await context.GymMemberships.AsNoTracking().SingleOrDefaultAsync(m => m.AccountId == accountId && m.GymId == gymId &&
            m.IsAccepted && m.IsEnabled && !m.IsBlocked && !m.StudentAccessSuspended && context.Gimnasios.Any(g => g.Id == m.GymId && g.IsEnabled), cancellationToken);
        return membership is null ? null : new Account(user.Id, membership.GymId, user.Email!, membership.Role)
        { IsPlatformAdministrator = user.IsPlatformAdministrator, MembershipRevision = membership.Revision };
    }

    /// <summary>Authenticates global credentials and selects a single available membership or preserves person-only context.</summary>
    public async Task<Account?> SignInAsync(int? gymId, string email, string password,
        CancellationToken cancellationToken)
    {
        var normalized = users.NormalizeEmail(email);
        var candidates = await context.Users.Where(u => u.NormalizedEmail == normalized).Take(2).ToArrayAsync(cancellationToken);
        // Every refusal is audited with its reason, while the caller always receives the same answer.
        if (candidates.Length != 1)
        {
            await RecordLoginFailureAsync(null, email, candidates.Length == 0 ? LoginFailureReason.UnknownEmail : LoginFailureReason.NoAccess, cancellationToken);
            return null;
        }
        var user = candidates[0];
        if (!user.IsEnabled)
        {
            await RecordLoginFailureAsync(user.Id, user.Email ?? email, LoginFailureReason.AccountDisabled, cancellationToken);
            return null;
        }
        var check = await signIn.CheckPasswordSignInAsync(user, password, true);
        if (!check.Succeeded)
        {
            await RecordLoginFailureAsync(user.Id, user.Email ?? email, check.IsLockedOut ? LoginFailureReason.LockedOut
                : check.IsNotAllowed ? LoginFailureReason.NotActivated : LoginFailureReason.WrongPassword, cancellationToken);
            return null;
        }
        var memberships = await ListMembershipsAsync(user.Id, cancellationToken);
        // Refuse only after verifying the password, and only when every admission in a live gym was revoked by staff.
        if (memberships.Count == 0 && !user.IsPlatformAdministrator && await context.GymMemberships.AsNoTracking().AnyAsync(m =>
                m.AccountId == user.Id && (m.IsBlocked || m.StudentAccessSuspended || m.IsAccepted && !m.IsEnabled) &&
                context.Gimnasios.Any(g => g.Id == m.GymId && g.IsEnabled && g.DeletedAt == null), cancellationToken))
        {
            await RecordLoginFailureAsync(user.Id, user.Email ?? email, LoginFailureReason.Unenrolled, cancellationToken);
            throw new DAL.Repositories.Exceptions.AccountUnenrolledException();
        }
        var session = await FindByIdAsync(memberships.Count == 1 ? memberships[0].GymId : null, user.Id, cancellationToken);
        var loginSession = session is null ? null : await ResolveSessionAsync(user, null, cancellationToken);
        if (session is null || loginSession is null)
        {
            await RecordLoginFailureAsync(user.Id, user.Email ?? email, LoginFailureReason.NoAccess, cancellationToken);
            return null;
        }
        await IssueSessionAsync(user, session, loginSession);
        return session;
    }

    /// <summary>Changes the confirmed person's password and rotates their global stamp through Identity without changing memberships.</summary>
    public async Task<bool> ChangePasswordAsync(string accountId, string currentPassword, string newPassword,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(accountId) || accountId.Length > 450)
            return false;
        var user = await context.Users.SingleOrDefaultAsync(u => u.Id == accountId &&
            u.EmailConfirmed && u.IsEnabled, cancellationToken);
        if (user is null)
            return false;

        // Identity validates both passwords and persists the hash and new security stamp in one concurrency-checked update;
        // the audit record, which marks the end of every session of the person, commits in the same transaction.
        cancellationToken.ThrowIfCancellationRequested();
        await using var transaction = await OwnTransactionAsync(cancellationToken);
        if (!(await users.ChangePasswordAsync(user, currentPassword, newPassword)).Succeeded) return false;
        AddSessionAudit(SessionAuditEvent.PasswordChanged, user.Id, user.Email);
        await context.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Resolves a person by unambiguous global email and queues recovery without selecting a gym.</summary>
    public async Task EnqueueAsync(string email, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // Resolve token infrastructure before lookup for eligible and ineligible requests alike.
        if (!users.Options.Tokens.ProviderMap.ContainsKey(PasswordResetTokenProvider.ProviderName))
            throw new InvalidOperationException("Recovery token provider is unavailable.");
        var normalized = users.NormalizeEmail(email);
        var utc = now.UtcDateTime;
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        // Until the guarded identity cutover, legacy rows can share an email. Never select, merge,
        // or recover one of those rows from a client-supplied gym selector. Include ineligible rows
        // in the ambiguity check so confirmation/enablement cannot silently select another person.
        var candidates = await context.Users.Where(u => u.NormalizedEmail == normalized)
            .Take(2).ToArrayAsync(cancellationToken);
        if (candidates.Length != 1 || !Eligible(candidates[0]))
        {
            await transaction.CommitAsync(cancellationToken);
            return;
        }
        var user = candidates[0];
        var binding = Bind(user.SecurityStamp);
        var pending = await context.PasswordRecoveryOutbox.AsNoTracking().Where(o => o.AccountId == user.Id &&
            o.SentAt == null && o.ConsumedAt == null && o.RevokedAt == null && o.ExpiresAt > utc &&
            o.StampBinding == binding).AnyAsync(cancellationToken);
        if (!pending)
        {
            var id = Guid.NewGuid();
            var identityToken = await users.GeneratePasswordResetTokenAsync(user);
            var envelope = protection.CreateProtector("Static-X.PasswordRecovery.v1")
                .Protect(id.ToString("N") + ":" + identityToken);
            context.PasswordRecoveryOutbox.Add(new PasswordRecoveryOutbox
            {
                Id = id,
                AccountId = user.Id,
                GymId = user.GymId,
                Role = user.Role,
                StampBinding = binding,
                CreatedAt = utc,
                ExpiresAt = utc.AddMinutes(30),
                NextAttemptAt = utc,
                ProtectedPayload = protection.CreateProtector("Static-X.PasswordRecoveryDelivery.v1", id.ToString("N")).Protect(envelope)
            });
            await context.SaveChangesAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>Consumes a current request and saves the Identity password and stamp in the same transaction.</summary>
    public async Task<string?> ResetAsync(string token, string password, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (token.Length > 8192 || string.IsNullOrWhiteSpace(password)) return null;
        string payload;
        try { payload = protection.CreateProtector("Static-X.PasswordRecovery.v1").Unprotect(token); }
        catch (CryptographicException) { return null; }
        if (payload.Length < 34 || payload[32] != ':' || !Guid.TryParseExact(payload[..32], "N", out var id)) return null;
        var identityToken = payload[33..];
        var utc = now.UtcDateTime;
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            // Claim before reading Identity. Concurrent replays serialize on this conditional write.
            var claimed = await context.PasswordRecoveryOutbox.Where(o => o.Id == id && o.ExpiresAt > utc &&
                o.ConsumedAt == null && o.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.ConsumedAt, utc), cancellationToken);
            if (claimed != 1) return null;
            var request = await context.PasswordRecoveryOutbox.AsNoTracking().SingleAsync(o => o.Id == id, cancellationToken);
            var user = await context.Users.SingleOrDefaultAsync(u => u.Id == request.AccountId, cancellationToken);
            if (user is null || !Matches(user, request)) return null;
            cancellationToken.ThrowIfCancellationRequested();
            var result = await users.ResetPasswordAsync(user, identityToken, password);
            // Identity verifies the token before validating the password, so a policy-only failure means a usable link:
            // the claim rolls back with the transaction and the caller may retry with another password.
            if (DAL.Repositories.Exceptions.PasswordRejectedException.IsPolicyOnly(result)) throw new DAL.Repositories.Exceptions.PasswordRejectedException();
            if (!result.Succeeded) return null;
            // ResetPasswordAsync rotates the stamp but deliberately does not reset lockout state.
            await context.PasswordRecoveryOutbox.Where(o => o.AccountId == user.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.ProtectedPayload, string.Empty)
                    .SetProperty(o => o.NextAttemptAt, (DateTime?)null)
                    .SetProperty(o => o.LeaseOwner, (Guid?)null)
                    .SetProperty(o => o.LeaseExpiresAt, (DateTime?)null)
                    .SetProperty(o => o.RevokedAt, o => o.Id != id && o.RevokedAt == null ? utc : o.RevokedAt), cancellationToken);
            AddSessionAudit(SessionAuditEvent.PasswordReset, user.Id, user.Email, now: utc);
            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return user.Id;
        }
        finally
        {
            // Disposal rolls back unsuccessful claims and Identity writes; discard their tracked copies too.
            context.ChangeTracker.Clear();
        }
    }

    /// <summary>Deletes a bounded batch of finished secrets or secrets linked to ineligible accounts independently of email.</summary>
    public async Task CleanupAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var utc = now.UtcDateTime;
        // Oldest expiry first bounds each iteration and prevents newer requests from starving older secrets.
        var candidates = await context.PasswordRecoveryOutbox.AsNoTracking().Where(o => o.ProtectedPayload != string.Empty)
            .OrderBy(o => o.ExpiresAt).ThenBy(o => o.Id).Take(100).ToListAsync(cancellationToken);
        var accountIds = candidates.Select(o => o.AccountId).Distinct().ToArray();
        var accounts = await context.Users.AsNoTracking().Where(u => accountIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, cancellationToken);
        var terminal = candidates.Where(o => o.ExpiresAt <= utc || o.ConsumedAt != null || o.RevokedAt != null || o.SentAt != null ||
            !accounts.TryGetValue(o.AccountId, out var user) || !Matches(user, o)).Select(o => o.Id).ToArray();
        await context.PasswordRecoveryOutbox.Where(o => terminal.Contains(o.Id) && o.ProtectedPayload != string.Empty)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.ProtectedPayload, string.Empty)
                .SetProperty(o => o.NextAttemptAt, (DateTime?)null)
                .SetProperty(o => o.LeaseOwner, (Guid?)null).SetProperty(o => o.LeaseExpiresAt, (DateTime?)null)
                .SetProperty(o => o.RevokedAt, o => o.ExpiresAt > utc && o.ConsumedAt == null && o.SentAt == null
                    ? o.RevokedAt ?? utc : o.RevokedAt), cancellationToken);
    }

    /// <summary>Leases a current delivery with exclusive ownership without performing maintenance.</summary>
    public async Task<PasswordRecoveryDelivery?> LeaseDueAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var utc = now.UtcDateTime;
        for (var attempt = 0; attempt < 8; attempt++)
        {
            var id = await context.PasswordRecoveryOutbox.AsNoTracking().Where(o => o.SentAt == null &&
                o.ProtectedPayload != string.Empty && o.ConsumedAt == null && o.RevokedAt == null && o.ExpiresAt > utc &&
                o.NextAttemptAt <= utc && (o.LeaseExpiresAt == null || o.LeaseExpiresAt <= utc))
                .OrderBy(o => o.NextAttemptAt).ThenBy(o => o.Id).Select(o => (Guid?)o.Id).FirstOrDefaultAsync(cancellationToken);
            if (id is null) return null;
            var owner = Guid.NewGuid();
            var claimed = await context.PasswordRecoveryOutbox.Where(o => o.Id == id && o.SentAt == null &&
                o.ConsumedAt == null && o.RevokedAt == null && o.ExpiresAt > utc && o.ProtectedPayload != string.Empty &&
                o.NextAttemptAt <= utc && (o.LeaseExpiresAt == null || o.LeaseExpiresAt <= utc))
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.LeaseOwner, owner)
                    .SetProperty(o => o.LeaseExpiresAt, utc.AddMinutes(5)), cancellationToken);
            if (claimed != 1) continue;
            var request = await context.PasswordRecoveryOutbox.AsNoTracking().SingleAsync(o => o.Id == id, cancellationToken);
            var user = await context.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == request.AccountId, cancellationToken);
            if (user is null || !Matches(user, request))
            {
                await RevokeAsync(request.Id, owner, utc, cancellationToken);
                continue;
            }
            return new PasswordRecoveryDelivery(request.Id, owner, user.Email!, request.ProtectedPayload,
                (user.FirstName + " " + user.LastName).Trim());
        }
        return null;
    }

    /// <summary>Persists the protected snapshot through conditional content and lease comparison before delivery.</summary>
    public async Task<bool> FreezeDeliveryAsync(PasswordRecoveryDelivery delivery, string protectedSnapshot, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (!protectedSnapshot.StartsWith(PasswordRecoveryDelivery.SnapshotPrefix, StringComparison.Ordinal)) return false;
        if (!await IsCurrentAsync(delivery, now, cancellationToken)) return false;
        var utc = now.UtcDateTime;
        return await context.PasswordRecoveryOutbox.Where(o => o.Id == delivery.RequestId && o.LeaseOwner == delivery.LeaseOwner &&
            o.LeaseExpiresAt > utc && o.ExpiresAt > utc && o.SentAt == null && o.ConsumedAt == null && o.RevokedAt == null &&
            o.ProtectedPayload == delivery.ProtectedPayload && !o.ProtectedPayload.StartsWith(PasswordRecoveryDelivery.SnapshotPrefix))
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.ProtectedPayload, protectedSnapshot), cancellationToken) == 1;
    }

    /// <summary>Verifies the lease and current stamp immediately before delivering the link.</summary>
    public async Task<bool> IsCurrentAsync(PasswordRecoveryDelivery delivery, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var utc = now.UtcDateTime;
        var request = await context.PasswordRecoveryOutbox.AsNoTracking().SingleOrDefaultAsync(o => o.Id == delivery.RequestId &&
            o.LeaseOwner == delivery.LeaseOwner && o.LeaseExpiresAt > utc && o.SentAt == null && o.ExpiresAt > utc &&
            o.ConsumedAt == null && o.RevokedAt == null && o.ProtectedPayload != string.Empty, cancellationToken);
        if (request is null) return false;
        var user = await context.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == request.AccountId, cancellationToken);
        if (user is not null && Matches(user, request)) return true;
        await RevokeAsync(request.Id, delivery.LeaseOwner, utc, cancellationToken);
        return false;
    }

    /// <summary>Confirms acceptance or schedules retries without releasing other leases or restoring deleted secrets.</summary>
    public async Task CompleteAsync(PasswordRecoveryDelivery delivery, DateTimeOffset now, bool accepted, CancellationToken cancellationToken)
    {
        var utc = now.UtcDateTime;
        var attempts = await context.PasswordRecoveryOutbox.AsNoTracking().Where(o => o.Id == delivery.RequestId &&
            o.LeaseOwner == delivery.LeaseOwner).Select(o => o.AttemptCount).SingleOrDefaultAsync(cancellationToken);
        var next = utc.AddMinutes(Math.Min(30, Math.Pow(2, Math.Min(attempts, 5))));
        await context.PasswordRecoveryOutbox.Where(o => o.Id == delivery.RequestId && o.LeaseOwner == delivery.LeaseOwner &&
            o.LeaseExpiresAt > utc && o.SentAt == null && o.ConsumedAt == null && o.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.AttemptCount, o => o.AttemptCount + 1)
                .SetProperty(o => o.SentAt, accepted ? utc : (DateTime?)null)
                .SetProperty(o => o.ProtectedPayload, o => accepted || o.ExpiresAt <= utc ? string.Empty : o.ProtectedPayload)
                .SetProperty(o => o.NextAttemptAt, o => !accepted && o.ExpiresAt > utc ? next : (DateTime?)null)
                .SetProperty(o => o.LeaseOwner, (Guid?)null)
                .SetProperty(o => o.LeaseExpiresAt, (DateTime?)null), cancellationToken);
    }

    /// <summary>Revokes and deletes the secret only when the lease belongs to the specified attempt.</summary>
    private Task<int> RevokeAsync(Guid id, Guid owner, DateTime utc, CancellationToken cancellationToken) =>
        context.PasswordRecoveryOutbox.Where(o => o.Id == id && o.LeaseOwner == owner)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.RevokedAt, utc)
                .SetProperty(o => o.ProtectedPayload, string.Empty).SetProperty(o => o.NextAttemptAt, (DateTime?)null)
                .SetProperty(o => o.LeaseOwner, (Guid?)null).SetProperty(o => o.LeaseExpiresAt, (DateTime?)null), cancellationToken);

    /// <summary>Requires enabled person credentials, confirmed email, a password and a stamp independently of memberships.</summary>
    private static bool Eligible(IdentityAccount user) => user.IsEnabled && user.EmailConfirmed && !string.IsNullOrEmpty(user.PasswordHash) &&
        !string.IsNullOrEmpty(user.SecurityStamp);

    /// <summary>Checks the eligible person and original stamp without treating the gym snapshot as authority.</summary>
    private static bool Matches(IdentityAccount user, PasswordRecoveryOutbox request) => Eligible(user) &&
        user.Id == request.AccountId && Bind(user.SecurityStamp) == request.StampBinding;

    /// <summary>Binds the request to the stamp without storing another plaintext copy.</summary>
    private static string Bind(string? stamp) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(stamp ?? string.Empty)));
}
