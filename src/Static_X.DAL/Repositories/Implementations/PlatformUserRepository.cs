using DAL.Repositories.Interfaces;
using Entity;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Reads person accounts and persists platform-wide blocking and platform administrator grants with last-administrator protection.</summary>
public sealed class PlatformUserRepository : IPlatformUserRepository
{
    private readonly StaticXDbContext context;
    private readonly IHttpContextAccessor? http;

    /// <summary>Receives the shared context used for person reads and guarded writes, and the request used to audit where a block came from.</summary>
    public PlatformUserRepository(StaticXDbContext context, IHttpContextAccessor? http = null)
    {
        this.context = context;
        this.http = http;
    }

    /// <summary>Queries an email-ordered page of people, optionally filtered by email or name, with their memberships in non-deleted gyms.</summary>
    public async Task<PlatformPersonPage> ListAsync(string? normalizedSearch, int offset, int pageSize, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        if (pageSize is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(pageSize));
        var query = context.Users.AsNoTracking();
        if (!string.IsNullOrEmpty(normalizedSearch))
            query = query.Where(u => u.NormalizedEmail!.Contains(normalizedSearch) || u.FirstName.ToUpper().Contains(normalizedSearch) ||
                u.LastName.ToUpper().Contains(normalizedSearch));
        var count = await query.CountAsync(ct);
        var people = await query.OrderBy(u => u.NormalizedEmail).ThenBy(u => u.Id).Skip(offset).Take(pageSize)
            .Select(u => new { u.Id, u.Email, u.FirstName, u.LastName, u.IsEnabled, u.EmailConfirmed, u.IsPlatformAdministrator })
            .ToListAsync(ct);
        var ids = people.Select(p => p.Id).ToArray();
        var memberships = await (from m in context.GymMemberships.AsNoTracking()
                                 join g in context.Gimnasios.AsNoTracking() on m.GymId equals g.Id
                                 where ids.Contains(m.AccountId) && g.DeletedAt == null
                                 select new { m.AccountId, m.GymId, g.Name, m.Role, m.IsEnabled, m.IsBlocked }).ToListAsync(ct);
        var items = people.Select(p => new PlatformPersonProjection(p.Id, p.Email ?? string.Empty, p.FirstName, p.LastName, p.IsEnabled,
                p.EmailConfirmed, p.IsPlatformAdministrator,
                memberships.Where(m => m.AccountId == p.Id).OrderBy(m => m.Name).ThenBy(m => m.GymId)
                    .Select(m => new PlatformPersonMembership(m.GymId, m.Name, m.Role, m.IsEnabled, m.IsBlocked)).ToArray()))
            .ToArray();
        return new PlatformPersonPage(items, count);
    }

    /// <summary>Blocks or restores a person everywhere; blocking rotates the security stamp so every open session ends.</summary>
    public async Task<AccessChangeOutcome> SetEnabledAsync(string actorAccountId, string accountId, bool enabled, CancellationToken ct)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        if (!await LockAdministratorsAsync(actorAccountId, accountId, ct)) return AccessChangeOutcome.NotFound;
        var person = await context.Users.SingleOrDefaultAsync(u => u.Id == accountId, ct);
        if (person is null) return AccessChangeOutcome.NotFound;
        if (string.Equals(actorAccountId, accountId, StringComparison.Ordinal)) return AccessChangeOutcome.SelfChange;
        if (person.IsEnabled == enabled)
        {
            await transaction.CommitAsync(ct);
            return AccessChangeOutcome.Applied;
        }
        if (!enabled && person.IsPlatformAdministrator && !await OtherActiveAdministratorExistsAsync(accountId, ct))
            return AccessChangeOutcome.LastAdministrator;
        person.IsEnabled = enabled;
        if (!enabled)
        {
            person.SecurityStamp = NewStamp();
            await AddBlockAuditAsync(actorAccountId, person, ct);
        }
        person.ConcurrencyStamp = Guid.NewGuid().ToString();
        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return AccessChangeOutcome.Applied;
    }

    /// <summary>Grants or revokes platform authority; grants need an active confirmed person without gym memberships, and the last administrator stays.</summary>
    public async Task<AccessChangeOutcome> SetPlatformAdministratorAsync(string actorAccountId, string accountId, bool grant, CancellationToken ct)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        if (!await LockAdministratorsAsync(actorAccountId, accountId, ct)) return AccessChangeOutcome.NotFound;
        var person = await context.Users.SingleOrDefaultAsync(u => u.Id == accountId, ct);
        if (person is null) return AccessChangeOutcome.NotFound;
        if (person.IsPlatformAdministrator == grant)
        {
            await transaction.CommitAsync(ct);
            return AccessChangeOutcome.Applied;
        }
        if (!grant)
        {
            if (string.Equals(actorAccountId, accountId, StringComparison.Ordinal)) return AccessChangeOutcome.SelfChange;
            if (person.IsEnabled && !await OtherActiveAdministratorExistsAsync(accountId, ct)) return AccessChangeOutcome.LastAdministrator;
        }
        else if (!person.IsEnabled || !person.EmailConfirmed || string.IsNullOrEmpty(person.PasswordHash) ||
                 await (from m in context.GymMemberships
                        join g in context.Gimnasios on m.GymId equals g.Id
                        where m.AccountId == accountId && m.IsAccepted && g.DeletedAt == null
                        select m).AnyAsync(ct))
            return AccessChangeOutcome.Conflict;
        person.IsPlatformAdministrator = grant;
        person.SecurityStamp = NewStamp();
        person.ConcurrencyStamp = Guid.NewGuid().ToString();
        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return AccessChangeOutcome.Applied;
    }

    /// <summary>Revalidates the actor as an active platform administrator and row-locks every administrator plus the target to serialize guarded writes.</summary>
    private async Task<bool> LockAdministratorsAsync(string actorAccountId, string accountId, CancellationToken ct)
    {
        await context.Users.Where(u => u.IsPlatformAdministrator || u.Id == accountId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.ConcurrencyStamp, u => u.ConcurrencyStamp), ct);
        return await context.Users.AsNoTracking().AnyAsync(u => u.Id == actorAccountId && u.IsPlatformAdministrator && u.IsEnabled && u.EmailConfirmed, ct);
    }

    /// <summary>Checks whether another enabled platform administrator would remain.</summary>
    private Task<bool> OtherActiveAdministratorExistsAsync(string accountId, CancellationToken ct) =>
        context.Users.AnyAsync(u => u.Id != accountId && u.IsPlatformAdministrator && u.IsEnabled && u.EmailConfirmed, ct);

    /// <summary>Creates a fresh security stamp that invalidates every cookie bound to the previous one.</summary>
    private static string NewStamp() => Guid.NewGuid().ToString("N").ToUpperInvariant();

    /// <summary>Stages the audit record of a platform block, which ends every session of the person, naming the administrator who acted.</summary>
    private async Task AddBlockAuditAsync(string actorAccountId, IdentityAccount person, CancellationToken ct)
    {
        var (ip, agent) = AuditClient.From(http?.HttpContext);
        context.Add(new SessionAuditEntry
        {
            Event = SessionAuditEvent.BlockedByAdministrator,
            OccurredAtUtc = DateTime.UtcNow,
            AccountId = person.Id,
            Email = person.Email ?? string.Empty,
            AdministratorId = actorAccountId,
            AdministratorEmail = await context.Users.AsNoTracking().Where(u => u.Id == actorAccountId).Select(u => u.Email).SingleOrDefaultAsync(ct),
            IpAddress = ip,
            UserAgent = agent,
            DeviceLabel = agent is null ? null : DeviceLabelParser.Parse(agent)
        });
    }
}
