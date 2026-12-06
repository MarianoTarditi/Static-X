namespace BLL.DTOs.Classes;

public sealed class ClassEnrolleePageResponse
{
    public ClassEnrolleePageResponse(IReadOnlyList<ClassEnrolleeResponse> items, int page, int pageSize, bool hasMore)
    {
        Items = items;
        Page = page;
        PageSize = pageSize;
        HasMore = hasMore;
    }

    public IReadOnlyList<ClassEnrolleeResponse> Items { get; }
    public int Page { get; }
    public int PageSize { get; }
    public bool HasMore { get; }
}
