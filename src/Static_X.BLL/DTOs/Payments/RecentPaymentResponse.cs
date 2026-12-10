using Entity;

namespace BLL.DTOs.Payments;

/// <summary>Exposes a recent payment and an optional entitled same-gym operator display.</summary>
public sealed class RecentPaymentResponse
{
    public long Id { get; }
    public int StudentId { get; }
    public string StudentName { get; }
    public long AmountCents { get; }
    public PaymentMethod Method { get; }
    public DateOnly PaidOn { get; }
    public DateTimeOffset RegisteredAt { get; }
    public bool IsVoid { get; }
    public string? OperatorDisplay { get; }

    public RecentPaymentResponse(long id, int studentId, string studentName, long amountCents, PaymentMethod method,
        DateOnly paidOn, DateTimeOffset registeredAt, bool isVoid, string? operatorDisplay)
    {
        Id = id;
        StudentId = studentId;
        StudentName = studentName;
        AmountCents = amountCents;
        Method = method;
        PaidOn = paidOn;
        RegisteredAt = registeredAt;
        IsVoid = isVoid;
        OperatorDisplay = operatorDisplay;
    }
}
