namespace Entity;

/// <summary>One page of fee collection audit records and the total that matched the filters.</summary>
public sealed class PaymentAuditPage
{
    public PaymentAuditPage(IReadOnlyList<PaymentAuditEntry> items, int totalCount)
    {
        Items = items;
        TotalCount = totalCount;
    }

    public IReadOnlyList<PaymentAuditEntry> Items { get; }
    public int TotalCount { get; }
}
