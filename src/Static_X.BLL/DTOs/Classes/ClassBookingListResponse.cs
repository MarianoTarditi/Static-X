namespace BLL.DTOs.Classes;

public sealed class ClassBookingListResponse
{
    public IReadOnlyList<ClassBookingItemResponse> Items { get; }
    public int Page { get; }
    public int PageSize { get; }
    public bool HasMore { get; }

    public ClassBookingListResponse(IReadOnlyList<ClassBookingItemResponse> items, int page, int pageSize, bool hasMore)
    {
        Items = items;
        Page = page;
        PageSize = pageSize;
        HasMore = hasMore;
    }
}
