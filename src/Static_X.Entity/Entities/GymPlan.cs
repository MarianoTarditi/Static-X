namespace Entity;

public sealed class GymPlan
{
    public long Id { get; set; }
    public int GymId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int? WeeklyBookingLimit { get; set; }
    public DateTimeOffset? ArchivedAt { get; set; }
}
