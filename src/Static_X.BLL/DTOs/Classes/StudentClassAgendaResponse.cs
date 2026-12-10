namespace BLL.DTOs.Classes;

public sealed class StudentClassAgendaResponse
{
    public StudentClassAgendaResponse(IReadOnlyList<StudentClassAgendaItemResponse> items, int page, int pageSize, int totalCount)
    {
        Items = items;
        Page = page;
        PageSize = pageSize;
        TotalCount = totalCount;
    }

    public IReadOnlyList<StudentClassAgendaItemResponse> Items { get; }
    public int Page { get; }
    public int PageSize { get; }
    public int TotalCount { get; }
}
