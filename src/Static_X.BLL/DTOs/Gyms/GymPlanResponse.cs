namespace BLL.DTOs.Gyms;

/// <summary>Describes a plan in the selected gym.</summary>
public sealed class GymPlanResponse
{
    public long Id { get; }
    public string Name { get; }
    public string? Description { get; }
    public DateTimeOffset? ArchivedAt { get; }

    public GymPlanResponse(long id, string name, string? description, DateTimeOffset? archivedAt)
    { Id = id; Name = name; Description = description; ArchivedAt = archivedAt; }
}
