namespace BLL.DTOs.Gyms;

/// <summary>Identifies the setup step to resume or marks the wizard complete.</summary>
public sealed class GymSetupRequest
{
    public GymSetupRequest() { }

    public string? Step { get; init; }
}
