namespace Entity;

/// <summary>Append-only audit record of one fee collection event; names are frozen and no foreign keys are declared so the row outlives what it describes.</summary>
public sealed class PaymentAuditEntry
{
    public PaymentAuditEntry() { }
    public long Id { get; set; }
    public int GymId { get; set; }
    public PaymentAuditEvent Event { get; set; } = null!;
    public DateTime OccurredAtUtc { get; set; }
    public string ActorId { get; set; } = string.Empty;
    public string ActorName { get; set; } = string.Empty;
    public int? StudentId { get; set; }
    public string? StudentName { get; set; }
    public long? PaymentId { get; set; }
    public long? AmountCents { get; set; }
    public PaymentMethod? Method { get; set; }
    // Exclusive coverage end of the student's latest valid payment before and after the event; null means no valid payment.
    public DateOnly? PaidUntilBefore { get; set; }
    public DateOnly? PaidUntilAfter { get; set; }
    public string? Detail { get; set; }
    // JSON snapshots of the audited row before and after the change.
    public string? Before { get; set; }
    public string? After { get; set; }
    public string? IpAddress { get; set; }
    public string? UserAgent { get; set; }
    public string? DeviceLabel { get; set; }
}
