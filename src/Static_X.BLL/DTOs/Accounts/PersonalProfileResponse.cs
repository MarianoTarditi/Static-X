namespace BLL.DTOs.Accounts;

/// <summary>Contains the personal display name independently of gym membership.</summary>
public sealed class PersonalProfileResponse
{
    public PersonalProfileResponse(string? displayName)
    {
        DisplayName = displayName;
    }

    public string? DisplayName { get; }
}
