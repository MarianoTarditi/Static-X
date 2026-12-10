using System.Text.Json.Serialization;

namespace BLL.DTOs.Gyms;

/// <summary>Replaces the four optional fields of the selected gym's profile.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class GymProfileSettingsRequest
{
    public GymProfileSettingsRequest()
    {
    }

    public string? DisplayName { get; init; }
    public string? Address { get; init; }
    public string? Phone { get; init; }
    public string? ContactEmail { get; init; }
}
