using Entity;

namespace DAL.Repositories.Interfaces;

/// <summary>Read-only queries over the fee collection and session audit records.</summary>
public interface IAuditRepository
{
    Task<PaymentAuditPage> PaymentEntriesAsync(int gymId, DateTime fromUtc, DateTime toUtc, string? student, string? user,
        PaymentAuditEvent? auditEvent, int offset, int take, CancellationToken ct);
    Task<StudentPaymentTrail?> StudentTrailAsync(int gymId, int studentId, CancellationToken ct);
    Task<SessionAuditSlice> SessionsAsync(int? gymId, DateTime fromUtc, DateTime toUtc, string? user, CancellationToken ct);
    Task<SessionAuditPage> SessionEventsAsync(int? gymId, DateTime fromUtc, DateTime toUtc, string? user, SessionAuditEvent? auditEvent,
        int offset, int take, CancellationToken ct);
}
