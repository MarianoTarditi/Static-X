namespace Entity;

/// <summary>Holds aggregate ledger facts for one receipt date and payment method.</summary>
public sealed class PaymentCollectionDay
{
    public DateOnly PaidOn { get; }
    public PaymentMethod Method { get; }
    public int ValidCount { get; }
    public long ValidCents { get; }
    public int VoidCount { get; }
    public long VoidCents { get; }

    public PaymentCollectionDay(DateOnly paidOn, PaymentMethod method, int validCount, long validCents, int voidCount, long voidCents)
    {
        PaidOn = paidOn;
        Method = method;
        ValidCount = validCount;
        ValidCents = validCents;
        VoidCount = voidCount;
        VoidCents = voidCents;
    }
}
