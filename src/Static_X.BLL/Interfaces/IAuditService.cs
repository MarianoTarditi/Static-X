using BLL.DTOs.Audit;

namespace BLL.Services.Interfaces;

/// <summary>Builds the read-only audit reports; a null gym means the whole platform.</summary>
public interface IAuditService
{
    Task<PaymentAuditPageResponse> PaymentEntriesAsync(int gymId, PaymentAuditRequest request, CancellationToken ct = default);
    Task<StudentPaymentTraceResponse?> StudentTraceAsync(int gymId, int studentId, CancellationToken ct = default);
    Task<SessionReportPageResponse> SessionsAsync(int? gymId, SessionAuditRequest request, CancellationToken ct = default);
    Task<SessionEventPageResponse> SessionEventsAsync(int? gymId, SessionEventAuditRequest request, CancellationToken ct = default);
}
