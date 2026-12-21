namespace Entity;

/// <summary>A bounded page of person accounts and the total matching count.</summary>
public sealed class PlatformPersonPage
{
    public IReadOnlyList<PlatformPersonProjection> Items { get; }
    public int TotalCount { get; }

    public PlatformPersonPage(IReadOnlyList<PlatformPersonProjection> items, int totalCount)
    {
        Items = items;
        TotalCount = totalCount;
    }
}
