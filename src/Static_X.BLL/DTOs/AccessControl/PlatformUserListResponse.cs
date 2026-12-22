namespace BLL.DTOs.AccessControl;

/// <summary>A bounded page of person accounts and the matching count.</summary>
public sealed class PlatformUserListResponse
{
    public IReadOnlyList<PlatformUserResponse> Items { get; }
    public int Page { get; }
    public int PageSize { get; }
    public int TotalCount { get; }

    public PlatformUserListResponse(IReadOnlyList<PlatformUserResponse> items, int page, int pageSize, int totalCount)
    {
        Items = items;
        Page = page;
        PageSize = pageSize;
        TotalCount = totalCount;
    }
}
