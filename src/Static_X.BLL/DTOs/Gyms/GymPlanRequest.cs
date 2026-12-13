namespace BLL.DTOs.Gyms;

/// <summary>Defines the editable plan details.</summary>
public sealed class GymPlanRequest
{
    public GymPlanRequest() { }
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
    public int? WeeklyBookingLimit { get; init; }
}
