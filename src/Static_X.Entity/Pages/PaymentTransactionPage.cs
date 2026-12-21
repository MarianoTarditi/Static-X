namespace Entity;

/// <summary>Contains a bounded page of projected ledger rows, the matching count and filter-wide valid/void totals.</summary>
public sealed class PaymentTransactionPage
{
    public IReadOnlyList<PaymentTransactionProjection> Items { get; }
    public int TotalCount { get; }
    public int ValidCount { get; }
    public long ValidCents { get; }
    public int VoidCount { get; }
    public long VoidCents { get; }

    public PaymentTransactionPage(IReadOnlyList<PaymentTransactionProjection> items, int totalCount, int validCount, long validCents,
        int voidCount, long voidCents)
    {
        Items = items;
        TotalCount = totalCount;
        ValidCount = validCount;
        ValidCents = validCents;
        VoidCount = voidCount;
        VoidCents = voidCents;
    }
}
