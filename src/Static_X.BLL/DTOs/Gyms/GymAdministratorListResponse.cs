namespace BLL.DTOs.Gyms;

/// <summary>A bounded page of gym administrators across all admission states.</summary>
public sealed class GymAdministratorListResponse
{
    public IReadOnlyList<GymAdministratorResponse> Items { get; }
    public int TotalCount { get; }
    public int Page { get; }
    public int PageSize { get; }
    public GymAdministratorListResponse(IReadOnlyList<GymAdministratorResponse> items, int totalCount, int page, int pageSize)
    {
        Items = items;
        TotalCount = totalCount;
        Page = page;
        PageSize = pageSize;
    }
}
