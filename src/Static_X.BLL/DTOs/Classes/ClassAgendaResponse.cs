namespace BLL.DTOs.Classes;

public sealed class ClassAgendaResponse
{
    public ClassAgendaResponse(IReadOnlyList<ClassScheduleResponse> items, int page, int pageSize, int totalCount)
    {
        Items = items;
        Page = page;
        PageSize = pageSize;
        TotalCount = totalCount;
    }

    public IReadOnlyList<ClassScheduleResponse> Items { get; }
    public int Page { get; }
    public int PageSize { get; }
    public int TotalCount { get; }
}
