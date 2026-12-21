namespace Entity;

/// <summary>Contains a bounded registration page and the server-side matching count.</summary>
public sealed class RecentPaymentPage
{
    public IReadOnlyList<RecentPaymentProjection> Items { get; }
    public int TotalCount { get; }

    public RecentPaymentPage(IReadOnlyList<RecentPaymentProjection> items, int totalCount)
    {
        Items = items;
        TotalCount = totalCount;
    }
}
