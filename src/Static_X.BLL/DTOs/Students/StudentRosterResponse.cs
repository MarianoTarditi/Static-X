namespace BLL.DTOs.Students;

/// <summary>Contains a filtered roster page and its Buenos Aires reference date.</summary>
public sealed class StudentRosterResponse
{
    public StudentRosterResponse(IReadOnlyList<StudentRosterRowResponse> items, int page, int pageSize, int totalCount, DateOnly businessDate)
    {
        Items = items;
        Page = page;
        PageSize = pageSize;
        TotalCount = totalCount;
        BusinessDate = businessDate;
    }

    public IReadOnlyList<StudentRosterRowResponse> Items { get; }
    public int Page { get; }
    public int PageSize { get; }
    public int TotalCount { get; }
    public DateOnly BusinessDate { get; }
}
