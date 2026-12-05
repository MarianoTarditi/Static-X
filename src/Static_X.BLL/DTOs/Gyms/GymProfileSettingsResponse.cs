namespace BLL.DTOs.Gyms;

/// <summary>Represents the configured profile and its effective display name.</summary>
public sealed class GymProfileSettingsResponse
{
    public GymProfileSettingsResponse(string? displayName, string effectiveDisplayName, string? address, string? phone, string? contactEmail)
    {
        DisplayName = displayName;
        EffectiveDisplayName = effectiveDisplayName;
        Address = address;
        Phone = phone;
        ContactEmail = contactEmail;
    }

    public string? DisplayName { get; }
    public string EffectiveDisplayName { get; }
    public string? Address { get; }
    public string? Phone { get; }
    public string? ContactEmail { get; }
}
