namespace BLL.DTOs.Classes;

public sealed class ClassWaitlistAdminPageResponse
{
    public ClassWaitlistAdminPageResponse(IReadOnlyList<ClassWaitlistAdminEntryResponse> items, int page, int pageSize, bool hasMore,
        Guid? nextEligibleEntryId)
    {
        Items = items;
        Page = page;
        PageSize = pageSize;
        HasMore = hasMore;
        NextEligibleEntryId = nextEligibleEntryId;
    }

    public IReadOnlyList<ClassWaitlistAdminEntryResponse> Items { get; }
    public int Page { get; }
    public int PageSize { get; }
    public bool HasMore { get; }
    public Guid? NextEligibleEntryId { get; }
}
