namespace BLL.DTOs.Classes;

/// <summary>Contains one page of attendance for an assigned class.</summary>
public sealed class ClassAttendancePageResponse
{
    public ClassAttendancePageResponse(IReadOnlyList<ClassAttendanceItemResponse> items, int page, int pageSize, bool hasMore)
    {
        Items = items;
        Page = page;
        PageSize = pageSize;
        HasMore = hasMore;
    }

    public IReadOnlyList<ClassAttendanceItemResponse> Items { get; }
    public int Page { get; }
    public int PageSize { get; }
    public bool HasMore { get; }
}
