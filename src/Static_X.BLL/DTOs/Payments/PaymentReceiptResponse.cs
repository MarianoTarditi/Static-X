using Entity;

namespace BLL.DTOs.Payments;

/// <summary>Provides the fields needed to display and print a payment receipt.</summary>
public sealed class PaymentReceiptResponse
{
    public PaymentReceiptResponse(long id, string gymName, string studentName, DateOnly paidOn, DateTimeOffset registeredAt,
        PaymentMethod method, long amountCents, DateOnly coverageStart, DateOnly coverageEndExclusive, bool isVoid)
    {
        Id = id;
        GymName = gymName;
        StudentName = studentName;
        PaidOn = paidOn;
        RegisteredAt = registeredAt;
        Method = method;
        AmountCents = amountCents;
        CoverageStart = coverageStart;
        CoverageEndExclusive = coverageEndExclusive;
        IsVoid = isVoid;
    }

    public long Id { get; }
    public string GymName { get; }
    public string StudentName { get; }
    public DateOnly PaidOn { get; }
    public DateTimeOffset RegisteredAt { get; }
    public PaymentMethod Method { get; }
    public long AmountCents { get; }
    public long BaseAmountCents => AmountCents - EnrollmentFeeCents + CashDiscountCents;
    public long EnrollmentFeeCents { get; init; }
    public long CashDiscountCents { get; init; }
    public DateOnly CoverageStart { get; }
    public DateOnly ExtensionStart { get; init; }
    public DateOnly CoverageEndExclusive { get; }
    public bool IsVoid { get; }
}
