namespace Entity;

/// <summary>Contains a page of same-gym reception projections and its filtered count.</summary>
public sealed class ReceptionHistoryPage
{
    public IReadOnlyList<ReceptionHistoryProjection> Items { get; }
    public int TotalCount { get; }

    public ReceptionHistoryPage(IReadOnlyList<ReceptionHistoryProjection> items, int totalCount)
    {
        Items = items;
        TotalCount = totalCount;
    }
}
