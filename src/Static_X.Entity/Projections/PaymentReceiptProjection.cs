namespace Entity;

/// <summary>Contains printable ledger data without internal audit fields.</summary>
public sealed class PaymentReceiptProjection
{
    public PaymentReceiptProjection() { }

    public long Id { get; init; }
    public string GymName { get; init; } = string.Empty;
    public string StudentName { get; init; } = string.Empty;
    public DateOnly PaidOn { get; init; }
    public DateTimeOffset RegisteredAt { get; init; }
    public PaymentMethod Method { get; init; } = null!;
    public long AmountCents { get; init; }
    public long EnrollmentFeeCents { get; init; }
    public long CashDiscountCents { get; init; }
    public DateOnly CoverageStart { get; init; }
    public DateOnly ExtensionStart { get; init; }
    public DateOnly CoverageEndExclusive { get; init; }
    public bool IsVoid { get; init; }
}
