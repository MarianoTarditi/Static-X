using Entity;

namespace BLL.DTOs.Reception;

/// <summary>Contains the original terms of a day pass sale.</summary>
public sealed class DayPassReceiptResponse
{
    public long Id { get; }
    public int StudentId { get; }
    public DateOnly BusinessDate { get; }
    public DateTimeOffset ExpiresAt { get; }
    public long AmountCents { get; }
    public PaymentMethod Method { get; }
    public DateTimeOffset RegisteredAt { get; }
    public string Currency => "ARS";

    public DayPassReceiptResponse(long id, int studentId, DateOnly businessDate, DateTimeOffset expiresAt, long amountCents,
        PaymentMethod method, DateTimeOffset registeredAt)
    {
        Id = id;
        StudentId = studentId;
        BusinessDate = businessDate;
        ExpiresAt = expiresAt;
        AmountCents = amountCents;
        Method = method;
        RegisteredAt = registeredAt;
    }
}
