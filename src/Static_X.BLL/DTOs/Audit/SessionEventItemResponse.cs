using Entity;

namespace BLL.DTOs.Audit;

/// <summary>One entry of the session event log, including failed sign-ins and their stored reason.</summary>
public sealed class SessionEventItemResponse
{
    public SessionEventItemResponse(long id, SessionAuditEvent auditEvent, DateTimeOffset occurredAt, string? accountId, string email, Guid? sessionId,
        LoginFailureReason? failureReason, string? administratorEmail, string? ipAddress, string? device, string? userAgent)
    {
        Id = id;
        Event = auditEvent;
        OccurredAt = occurredAt;
        AccountId = accountId;
        Email = email;
        SessionId = sessionId;
        FailureReason = failureReason;
        AdministratorEmail = administratorEmail;
        IpAddress = ipAddress;
        Device = device;
        UserAgent = userAgent;
    }

    public long Id { get; }
    public SessionAuditEvent Event { get; }
    public DateTimeOffset OccurredAt { get; }
    public string? AccountId { get; }
    public string Email { get; }
    public Guid? SessionId { get; }
    public LoginFailureReason? FailureReason { get; }
    public string? AdministratorEmail { get; }
    public string? IpAddress { get; }
    public string? Device { get; }
    public string? UserAgent { get; }
}
