namespace Entity;

/// <summary>Append-only audit record of one session event; the email is frozen and no foreign keys are declared so the row outlives the session or person.</summary>
public sealed class SessionAuditEntry
{
    public SessionAuditEntry() { }
    public long Id { get; set; }
    public SessionAuditEvent Event { get; set; } = null!;
    public DateTime OccurredAtUtc { get; set; }
    // Null only when a failed sign-in used an email that matches no person.
    public string? AccountId { get; set; }
    public string Email { get; set; } = string.Empty;
    public Guid? SessionId { get; set; }
    public DateTime? SessionExpiresAtUtc { get; set; }
    public LoginFailureReason? FailureReason { get; set; }
    public string? AdministratorId { get; set; }
    public string? AdministratorEmail { get; set; }
    public string? IpAddress { get; set; }
    public string? UserAgent { get; set; }
    public string? DeviceLabel { get; set; }
}
