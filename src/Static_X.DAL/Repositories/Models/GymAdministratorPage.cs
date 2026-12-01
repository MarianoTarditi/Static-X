using Entity;

namespace DAL.Repositories.Models;

public sealed class GymAdministratorPage
{
    public IReadOnlyList<GymAdministratorProjection> Items { get; }
    public int TotalCount { get; }
    public GymAdministratorPage(IReadOnlyList<GymAdministratorProjection> items, int totalCount)
    {
        Items = items;
        TotalCount = totalCount;
    }
}
