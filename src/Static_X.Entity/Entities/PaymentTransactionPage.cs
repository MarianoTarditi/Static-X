namespace Entity;

/// <summary>Contains a bounded page of projected ledger rows and the matching count.</summary>
public sealed class PaymentTransactionPage
{
    public IReadOnlyList<PaymentTransactionProjection> Items { get; }
    public int TotalCount { get; }

    public PaymentTransactionPage(IReadOnlyList<PaymentTransactionProjection> items, int totalCount)
    {
        Items = items;
        TotalCount = totalCount;
    }
}
