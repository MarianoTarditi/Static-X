namespace BLL.DTOs.Gyms;

/// <summary>Reports the selected gym's saved setup progress.</summary>
public sealed class GymSetupResponse
{
    public string Step { get; }
    public DateTimeOffset? UpdatedAt { get; }

    public GymSetupResponse(string step, DateTimeOffset? updatedAt)
    {
        Step = step;
        UpdatedAt = updatedAt;
    }
}
