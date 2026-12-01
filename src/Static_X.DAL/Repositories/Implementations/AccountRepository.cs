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

/// <summary>Persiste cuentas, autenticación, recuperación y acceso de entrenadores con aislamiento de gimnasio.</summary>
public sealed class AccountRepository : IAccountRepository
{
    /// <summary>Consulta solo membresías aceptadas y habilitadas de una persona confirmada con gimnasios operativos.</summary>
    public async Task<IReadOnlyList<MembershipOption>> ListMembershipsAsync(string accountId, CancellationToken cancellationToken)
    {
        return await (from m in context.GymMemberships.AsNoTracking()
                      join g in context.Gimnasios.AsNoTracking() on m.GymId equals g.Id
                      join u in context.Users.AsNoTracking() on m.AccountId equals u.Id
                      where u.Id == accountId && u.IsEnabled && u.EmailConfirmed && m.IsAccepted && m.IsEnabled && !m.IsBlocked && !m.StudentAccessSuspended && g.IsEnabled
                      orderby g.Id
                      select new MembershipOption(g.Id, g.Name, m.Role)).ToArrayAsync(cancellationToken);
    }

    /// <summary>Revalida persona, sello original y membresía bajo el mutex antes de emitir el contexto seleccionado.</summary>
    public async Task<Account?> SelectMembershipAsync(string accountId, int gymId, string securityStamp, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        if (await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken) != 1) return null;
        var user = await context.Users.SingleOrDefaultAsync(u => u.Id == accountId && u.IsEnabled && u.EmailConfirmed && u.SecurityStamp == securityStamp, cancellationToken);
        if (user is null || !string.Equals(user.SecurityStamp, securityStamp, StringComparison.Ordinal)) return null;
        var session = await FindByIdAsync(gymId, accountId, cancellationToken);
        if (session is null) return null;
        await transaction.CommitAsync(cancellationToken);
        await IssueSessionAsync(user, session);
        return session;
    }

    /// <summary>Emite solo autoridad personal, plataforma persistida y el contexto de membresía previamente revalidado.</summary>
    private Task IssueSessionAsync(IdentityAccount user, Account session)
    {
        var claims = new List<Claim>();
        if (session.GymId is int gym && session.Role is AccountRole role && session.MembershipRevision is Guid revision)
        {
            claims.Add(new Claim("gym_id", gym.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            claims.Add(new Claim("membership_revision", revision.ToString("N")));
            claims.Add(new Claim(ClaimTypes.Role, role.ToString()));
        }
        if (user.IsPlatformAdministrator) claims.Add(new Claim(ClaimTypes.Role, nameof(AccountRole.SuperAdmin)));
        return signIn.SignInWithClaimsAsync(user, false, claims);
    }
    private readonly StaticXDbContext context;
    private readonly UserManager<IdentityAccount> users;
    private readonly SignInManager<IdentityAccount> signIn;
    private readonly IDataProtectionProvider protection;

    /// <summary>Recibe el contexto compartido, los administradores de Identity y la protección persistente de secretos.</summary>
    public AccountRepository(StaticXDbContext context, UserManager<IdentityAccount> users,
        SignInManager<IdentityAccount> signIn, IDataProtectionProvider protection)
    {
        this.context = context;
        this.users = users;
        this.signIn = signIn;
        this.protection = protection;
    }

    /// <summary>Consulta una página ordenada de todos los entrenadores del gimnasio mediante una proyección sin credenciales ni seguimiento.</summary>
    public async Task<DAL.Repositories.Models.TrainerAccountPage> ListTrainersAsync(int gymId, int offset, int pageSize,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gymId);
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        if (pageSize is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(pageSize));
        var query = from m in context.GymMemberships.AsNoTracking()
                    join u in context.Users.AsNoTracking() on m.AccountId equals u.Id
                    where m.GymId == gymId && m.Role == AccountRole.Trainer
                    select new { u.Id, u.Email, m.IsEnabled, u.EmailConfirmed };
        var count = await query.CountAsync(cancellationToken);
        var items = await query.OrderBy(u => u.Id).Skip(offset).Take(pageSize)
            .Select(u => new TrainerAccountProjection(u.Id, u.Email!, u.IsEnabled, u.EmailConfirmed)).ToListAsync(cancellationToken);
        return new DAL.Repositories.Models.TrainerAccountPage(items, count);
    }

    /// <summary>Bloquea o rehabilita solo la membresía Trainer con revisión independiente sin alterar credenciales personales.</summary>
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
            var updated = await context.GymMemberships.Where(m => m.AccountId == accountId && m.GymId == gymId &&
                    m.Role == AccountRole.Trainer && m.Revision == membership.Revision)
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.IsEnabled, admitted).SetProperty(m => m.IsBlocked, !enabled)
                    .SetProperty(m => m.Revision, revision), cancellationToken);
            if (updated != 1) throw new DbUpdateConcurrencyException("The trainer membership changed concurrently.");
        }
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Crea credenciales y su membresía explícita en una transacción serializada por el gimnasio.</summary>
    public async Task<Account> CreateAsync(int gymId, string email, string password, AccountRole role,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (gymId <= 0 || !Enum.IsDefined(role) || role == AccountRole.SuperAdmin)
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

    /// <summary>Normaliza el correo global y proyecta solo el rol de la membresía explícita del gimnasio solicitado.</summary>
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

    /// <summary>Proyecta la persona confirmada y únicamente la membresía propia vigente del contexto solicitado.</summary>
    public async Task<Account?> FindByIdAsync(int? gymId, string accountId, CancellationToken cancellationToken)
    {
        var user = await context.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == accountId && u.EmailConfirmed && u.IsEnabled, cancellationToken);
        if (user is null) return null;
        if (gymId is null) return new Account(user.Id, null, user.Email!, user.IsPlatformAdministrator ? AccountRole.SuperAdmin : null)
        { IsPlatformAdministrator = user.IsPlatformAdministrator };
        var membership = await context.GymMemberships.AsNoTracking().SingleOrDefaultAsync(m => m.AccountId == accountId && m.GymId == gymId &&
            m.IsAccepted && m.IsEnabled && !m.IsBlocked && !m.StudentAccessSuspended && context.Gimnasios.Any(g => g.Id == m.GymId && g.IsEnabled), cancellationToken);
        return membership is null ? null : new Account(user.Id, membership.GymId, user.Email!, membership.Role)
        { IsPlatformAdministrator = user.IsPlatformAdministrator, MembershipRevision = membership.Revision };
    }

    /// <summary>Autentica credenciales globales y selecciona una única membresía disponible o conserva el contexto personal.</summary>
    public async Task<Account?> SignInAsync(int? gymId, string email, string password,
        CancellationToken cancellationToken)
    {
        var normalized = users.NormalizeEmail(email);
        var candidates = await context.Users.Where(u => u.NormalizedEmail == normalized).Take(2).ToArrayAsync(cancellationToken);
        if (candidates.Length != 1 || !candidates[0].IsEnabled) return null;
        var user = candidates[0];
        if (!(await signIn.CheckPasswordSignInAsync(user, password, true)).Succeeded) return null;
        var memberships = await ListMembershipsAsync(user.Id, cancellationToken);
        var session = await FindByIdAsync(memberships.Count == 1 ? memberships[0].GymId : null, user.Id, cancellationToken);
        if (session is null) return null;
        await IssueSessionAsync(user, session);
        return session;
    }

    /// <summary>Cambia la contraseña de la persona confirmada y rota su sello global mediante Identity sin alterar membresías.</summary>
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

        // Identity validates both passwords and persists the hash and new security stamp in one concurrency-checked update.
        cancellationToken.ThrowIfCancellationRequested();
        return (await users.ChangePasswordAsync(user, currentPassword, newPassword)).Succeeded;
    }

    /// <summary>Resuelve una persona por correo global no ambiguo y encola su recuperación sin seleccionar gimnasio.</summary>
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

    /// <summary>Consume una solicitud vigente y guarda contraseña y sello de Identity en la misma transacción.</summary>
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
            if (!result.Succeeded) return null;
            // ResetPasswordAsync rotates the stamp but deliberately does not reset lockout state.
            await context.PasswordRecoveryOutbox.Where(o => o.AccountId == user.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.ProtectedPayload, string.Empty)
                    .SetProperty(o => o.NextAttemptAt, (DateTime?)null)
                    .SetProperty(o => o.LeaseOwner, (Guid?)null)
                    .SetProperty(o => o.LeaseExpiresAt, (DateTime?)null)
                    .SetProperty(o => o.RevokedAt, o => o.Id != id && o.RevokedAt == null ? utc : o.RevokedAt), cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return user.Id;
        }
        finally
        {
            // Disposal rolls back unsuccessful claims and Identity writes; discard their tracked copies too.
            context.ChangeTracker.Clear();
        }
    }

    /// <summary>Borra un lote acotado de secretos terminados o vinculados a cuentas ya no vigentes sin depender del correo.</summary>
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

    /// <summary>Reserva un envío vigente con propietario exclusivo sin ejecutar tareas de mantenimiento.</summary>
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
            return new PasswordRecoveryDelivery(request.Id, owner, user.Email!, request.ProtectedPayload);
        }
        return null;
    }

    /// <summary>Persiste la instantánea protegida mediante comparación condicional de contenido y reserva antes del envío.</summary>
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

    /// <summary>Verifica la reserva y el sello actual inmediatamente antes de entregar el enlace.</summary>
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

    /// <summary>Confirma la aceptación o programa reintentos sin liberar reservas ajenas ni recuperar secretos borrados.</summary>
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

    /// <summary>Revoca y borra el secreto solamente cuando la reserva pertenece al intento indicado.</summary>
    private Task<int> RevokeAsync(Guid id, Guid owner, DateTime utc, CancellationToken cancellationToken) =>
        context.PasswordRecoveryOutbox.Where(o => o.Id == id && o.LeaseOwner == owner)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.RevokedAt, utc)
                .SetProperty(o => o.ProtectedPayload, string.Empty).SetProperty(o => o.NextAttemptAt, (DateTime?)null)
                .SetProperty(o => o.LeaseOwner, (Guid?)null).SetProperty(o => o.LeaseExpiresAt, (DateTime?)null), cancellationToken);

    /// <summary>Exige credenciales personales habilitadas, correo confirmado, contraseña y sello sin depender de membresías.</summary>
    private static bool Eligible(IdentityAccount user) => user.IsEnabled && user.EmailConfirmed && !string.IsNullOrEmpty(user.PasswordHash) &&
        !string.IsNullOrEmpty(user.SecurityStamp);

    /// <summary>Comprueba la persona elegible y su sello original sin convertir la instantánea de gimnasio en autoridad.</summary>
    private static bool Matches(IdentityAccount user, PasswordRecoveryOutbox request) => Eligible(user) &&
        user.Id == request.AccountId && Bind(user.SecurityStamp) == request.StampBinding;

    /// <summary>Vincula la solicitud al sello sin almacenar otra copia en claro.</summary>
    private static string Bind(string? stamp) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(stamp ?? string.Empty)));
}
