namespace BLL.DTOs.Audit;

/// <summary>One session started in the period: who, from where, how long it lasted and how it ended.</summary>
public sealed class SessionReportItemResponse
{
    public SessionReportItemResponse(Guid sessionId, string? accountId, string email, DateTimeOffset startedAt, DateTimeOffset? endedAt, string status,
        int durationMinutes, string? ipAddress, string? device)
    {
        SessionId = sessionId;
        AccountId = accountId;
        Email = email;
        StartedAt = startedAt;
        EndedAt = endedAt;
        Status = status;
        DurationMinutes = durationMinutes;
        IpAddress = ipAddress;
        Device = device;
    }

    public Guid SessionId { get; }
    public string? AccountId { get; }
    public string Email { get; }
    public DateTimeOffset StartedAt { get; }
    public DateTimeOffset? EndedAt { get; }
    // Machine code: Active, Logout, Revoked, OtherSessionsRevoked, Replaced, PasswordChanged, PasswordReset, Blocked or Expired.
    public string Status { get; }
    public int DurationMinutes { get; }
    public string? IpAddress { get; }
    public string? Device { get; }
}
