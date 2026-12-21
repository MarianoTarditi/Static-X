using Entity;

namespace BLL.DTOs.Audit;

/// <summary>One fee collection audit record: what happened, who did it, when, from where, and how the student's coverage changed.</summary>
public sealed class PaymentAuditItemResponse
{
    public PaymentAuditItemResponse(long id, PaymentAuditEvent auditEvent, DateTimeOffset occurredAt, string actorName, int? studentId,
        string? studentName, long? paymentId, long? amountCents, PaymentMethod? method, DateOnly? paidUntilBefore, DateOnly? paidUntilAfter,
        string? detail, IReadOnlyList<AuditFieldChangeResponse> changes, string? ipAddress, string? device)
    {
        Id = id;
        Event = auditEvent;
        OccurredAt = occurredAt;
        ActorName = actorName;
        StudentId = studentId;
        StudentName = studentName;
        PaymentId = paymentId;
        AmountCents = amountCents;
        Method = method;
        PaidUntilBefore = paidUntilBefore;
        PaidUntilAfter = paidUntilAfter;
        Detail = detail;
        Changes = changes;
        IpAddress = ipAddress;
        Device = device;
    }

    public long Id { get; }
    public PaymentAuditEvent Event { get; }
    public DateTimeOffset OccurredAt { get; }
    public string ActorName { get; }
    public int? StudentId { get; }
    public string? StudentName { get; }
    public long? PaymentId { get; }
    public long? AmountCents { get; }
    public PaymentMethod? Method { get; }
    // Exclusive coverage ends: the student is covered until the day before.
    public DateOnly? PaidUntilBefore { get; }
    public DateOnly? PaidUntilAfter { get; }
    public string? Detail { get; }
    public IReadOnlyList<AuditFieldChangeResponse> Changes { get; }
    public string? IpAddress { get; }
    public string? Device { get; }
}
