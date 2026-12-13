namespace BLL.DTOs.Gyms;

/// <summary>Describes a plan in the selected gym.</summary>
public sealed class GymPlanResponse
{
    public long Id { get; }
    public string Name { get; }
    public string? Description { get; }
    public DateTimeOffset? ArchivedAt { get; }
    public int? WeeklyBookingLimit { get; }

    public GymPlanResponse(long id, string name, string? description, DateTimeOffset? archivedAt, int? weeklyBookingLimit = null)
    { Id = id; Name = name; Description = description; ArchivedAt = archivedAt; WeeklyBookingLimit = weeklyBookingLimit; }
}
