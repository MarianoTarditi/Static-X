using Entity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace DAL.Repositories.Implementation;

/// <summary>Stores and revokes individual login sessions.</summary>
public sealed partial class AccountRepository
{
    private const string SessionClaim = "account_session_id";

    private CookieAuthenticationOptions SessionCookieOptions => signIn.Context.RequestServices
        .GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(IdentityConstants.ApplicationScheme);

    /// <summary>Uses the same clock as the application cookie.</summary>
    private DateTime SessionNow() => (SessionCookieOptions.TimeProvider ?? TimeProvider.System).GetUtcNow().UtcDateTime;

    /// <summary>Filters sessions by owner, current credential binding and absolute lifetime.</summary>
    private IQueryable<AccountSession> ActiveSessions(string accountId, string stamp, DateTime now)
    {
        var binding = Bind(stamp);
        return context.Set<AccountSession>().Where(row => row.AccountId == accountId && row.StampBinding == binding &&
            row.RevokedAtUtc == null && row.ExpiresAtUtc > now);
    }

    /// <summary>Checks that the cookie's individual session is still active.</summary>
    public Task<bool> IsSessionActiveAsync(string accountId, string stamp, Guid sessionId, CancellationToken ct) =>
        ActiveSessions(accountId, stamp, SessionNow()).AnyAsync(row => row.Id == sessionId, ct);

    /// <summary>Lists active sessions for the current credentials in deterministic order.</summary>
    public async Task<IReadOnlyList<AccountSession>> ListSessionsAsync(string accountId, string stamp, int offset, CancellationToken ct) =>
        await ActiveSessions(accountId, stamp, SessionNow()).AsNoTracking().OrderByDescending(row => row.CreatedAtUtc)
            .ThenBy(row => row.Id).Skip(offset).Take(20).ToArrayAsync(ct);

    /// <summary>Revokes only an active session owned by the caller if the calling session is still valid.</summary>
    public async Task<bool> RevokeSessionAsync(string accountId, string stamp, Guid currentId, Guid targetId, CancellationToken ct)
    {
        var now = SessionNow();
        var active = ActiveSessions(accountId, stamp, now);
        await using var transaction = await OwnTransactionAsync(ct);
        if (await active.Where(row => row.Id == targetId && active.Any(caller => caller.Id == currentId) &&
            context.Users.Any(person => person.Id == accountId && person.SecurityStamp == stamp && person.IsEnabled && person.EmailConfirmed))
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.RevokedAtUtc, now), ct) != 1) return false;
        AddSessionAudit(targetId == currentId ? SessionAuditEvent.Logout : SessionAuditEvent.SessionRevoked, accountId,
            await PersonEmailAsync(accountId, ct), targetId, now: now);
        await context.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return true;
    }

    /// <summary>Reads the person's current email to freeze it in an audit record.</summary>
    private async Task<string> PersonEmailAsync(string accountId, CancellationToken ct) =>
        await context.Users.AsNoTracking().Where(person => person.Id == accountId).Select(person => person.Email).SingleOrDefaultAsync(ct) ?? string.Empty;

    /// <summary>Revokes every active session of the caller except the calling one; returns how many were closed, or null if the caller is no longer valid.</summary>
    public async Task<int?> RevokeOtherSessionsAsync(string accountId, string stamp, Guid currentId, CancellationToken ct)
    {
        var now = SessionNow();
        var active = ActiveSessions(accountId, stamp, now);
        await using var transaction = await OwnTransactionAsync(ct);
        if (!await active.AnyAsync(row => row.Id == currentId, ct) ||
            !await context.Users.AnyAsync(person => person.Id == accountId && person.SecurityStamp == stamp && person.IsEnabled && person.EmailConfirmed, ct))
            return null;
        var closed = await active.Where(row => row.Id != currentId).Select(row => row.Id).ToArrayAsync(ct);
        var count = await context.Set<AccountSession>().Where(row => closed.Contains(row.Id))
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.RevokedAtUtc, now), ct);
        // One record per closed session, so each session of the report knows how it ended.
        var email = await PersonEmailAsync(accountId, ct);
        foreach (var id in closed) AddSessionAudit(SessionAuditEvent.OtherSessionsRevoked, accountId, email, id, now: now);
        await context.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return count;
    }

    /// <summary>Creates a login session or reuses a validated one when selecting a gym.</summary>
    private async Task<AccountSession?> ResolveSessionAsync(IdentityAccount person, Guid? existing, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(person.SecurityStamp)) return null;
        var now = SessionNow();
        if (existing is Guid id)
            return await ActiveSessions(person.Id, person.SecurityStamp, now).AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct);

        var binding = Bind(person.SecurityStamp);
        var superseded = SupersededSessionId(person.Id);
        await using var transaction = await OwnTransactionAsync(ct);
        // A sign-in that replaces this browser's still active session ends it; that ending is audited too.
        if (superseded is Guid replaced && await ActiveSessions(person.Id, person.SecurityStamp, now).AnyAsync(row => row.Id == replaced, ct))
            AddSessionAudit(SessionAuditEvent.SessionReplaced, person.Id, person.Email, replaced, now: now);
        await context.Set<AccountSession>().Where(row => row.AccountId == person.Id &&
            (row.ExpiresAtUtc <= now || row.RevokedAtUtc != null || row.Id == superseded)).ExecuteDeleteAsync(ct);
        var session = new AccountSession { Id = Guid.NewGuid(), AccountId = person.Id, StampBinding = binding,
            CreatedAtUtc = now, ExpiresAtUtc = now.Add(SessionCookieOptions.ExpireTimeSpan),
            DeviceLabel = DeviceLabelParser.Parse(signIn.Context.Request.Headers.UserAgent.ToString()) };
        context.Add(session);
        AddSessionAudit(SessionAuditEvent.LoginSucceeded, person.Id, person.Email, session.Id, session.ExpiresAtUtc, now: now);
        await context.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return session;
    }

    /// <summary>Returns the session this browser already held for the same person, which a new sign-in replaces.</summary>
    private Guid? SupersededSessionId(string personId)
    {
        var principal = signIn.Context.User;
        if (principal.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value != personId) return null;
        return Guid.TryParseExact(principal.FindFirst(SessionClaim)?.Value, "N", out var id) ? id : null;
    }

    /// <summary>Preserves the server-side expiration when issuing a replacement cookie.</summary>
    private static AuthenticationProperties SessionProperties(AccountSession session) => new()
    {
        IssuedUtc = new DateTimeOffset(DateTime.SpecifyKind(session.CreatedAtUtc, DateTimeKind.Utc)),
        ExpiresUtc = new DateTimeOffset(DateTime.SpecifyKind(session.ExpiresAtUtc, DateTimeKind.Utc)),
        AllowRefresh = false
    };
}
