namespace BLL.DTOs.Students;

/// <summary>Contains a bounded page of movements and the total in the selected interval.</summary>
public sealed class StudentMovementDetailPageResponse
{
    public StudentMovementDetailPageResponse(int page, int pageSize, long totalCount, IReadOnlyList<StudentMovementDetailResponse> items)
    {
        Page = page;
        PageSize = pageSize;
        TotalCount = totalCount;
        Items = items;
    }

    public int Page { get; }
    public int PageSize { get; }
    public long TotalCount { get; }
    public IReadOnlyList<StudentMovementDetailResponse> Items { get; }
}
