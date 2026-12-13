namespace BLL.DTOs.Gyms;

public sealed class GymTrialRequestPageResponse
{
    public GymTrialRequestPageResponse(IReadOnlyList<GymTrialRequestResponse> items, int page, int pageSize, int totalCount)
    {
        Items = items;
        Page = page;
        PageSize = pageSize;
        TotalCount = totalCount;
    }

    public IReadOnlyList<GymTrialRequestResponse> Items { get; }
    public int Page { get; }
    public int PageSize { get; }
    public int TotalCount { get; }
}
