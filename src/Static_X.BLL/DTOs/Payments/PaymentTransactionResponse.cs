using Entity;

namespace BLL.DTOs.Payments;

/// <summary>Exposes only the fields needed by the gym transaction list.</summary>
public sealed class PaymentTransactionResponse
{
    public long Id { get; }
    public int StudentId { get; }
    public string StudentName { get; }
    public DateOnly PaidOn { get; }
    public DateTimeOffset RegisteredAt { get; }
    public PaymentMethod Method { get; }
    public long AmountCents { get; }
    public bool IsVoid { get; }

    public PaymentTransactionResponse(long id, int studentId, string studentName, DateOnly paidOn,
        DateTimeOffset registeredAt, PaymentMethod method, long amountCents, bool isVoid)
    {
        Id = id;
        StudentId = studentId;
        StudentName = studentName;
        PaidOn = paidOn;
        RegisteredAt = registeredAt;
        Method = method;
        AmountCents = amountCents;
        IsVoid = isVoid;
    }
}
