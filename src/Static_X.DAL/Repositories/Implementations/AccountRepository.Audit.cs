using Entity;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Adds session audit records to the same unit of work as the session change they describe.</summary>
public sealed partial class AccountRepository
{
    /// <summary>Returns the current HTTP request, or null when the repository runs outside one.</summary>
    private HttpContext? AuditHttpContext()
    {
        try { return signIn.Context; }
        catch (InvalidOperationException) { return null; }
    }

    /// <summary>Stages a session audit record with the client address, User-Agent and device label of the current request.</summary>
    private SessionAuditEntry AddSessionAudit(SessionAuditEvent auditEvent, string? accountId, string? email, Guid? sessionId = null,
        DateTime? expiresAtUtc = null, LoginFailureReason? reason = null, DateTime? now = null)
    {
        var http = AuditHttpContext();
        var (ip, agent) = AuditClient.From(http);
        var normalized = (email ?? string.Empty).Trim();
        var entry = new SessionAuditEntry
        {
            Event = auditEvent,
            OccurredAtUtc = now ?? SessionNowOrUtc(),
            AccountId = accountId,
            Email = normalized.Length > 256 ? normalized[..256] : normalized,
            SessionId = sessionId,
            SessionExpiresAtUtc = expiresAtUtc,
            FailureReason = reason,
            IpAddress = ip,
            UserAgent = agent,
            DeviceLabel = agent is null ? null : DeviceLabelParser.Parse(agent)
        };
        context.Add(entry);
        return entry;
    }

    /// <summary>Records a refused sign-in immediately; the reason is stored and never returned to the caller.</summary>
    private async Task RecordLoginFailureAsync(string? accountId, string email, LoginFailureReason reason, CancellationToken ct)
    {
        AddSessionAudit(SessionAuditEvent.LoginFailed, accountId, email, reason: reason);
        await context.SaveChangesAsync(ct);
    }

    /// <summary>Starts a transaction for a session change and its audit record unless the caller already runs one.</summary>
    private async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction?> OwnTransactionAsync(CancellationToken ct) =>
        context.Database.CurrentTransaction is null ? await context.Database.BeginTransactionAsync(ct) : null;

    /// <summary>Uses the cookie clock inside a request and the system clock otherwise.</summary>
    private DateTime SessionNowOrUtc() => AuditHttpContext() is null ? DateTime.UtcNow : SessionNow();
}
