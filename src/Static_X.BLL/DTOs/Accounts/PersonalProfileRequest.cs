namespace BLL.DTOs.Accounts;

/// <summary>Replaces the person's optional display name.</summary>
public sealed class PersonalProfileRequest
{
    public PersonalProfileRequest() { }

    public required string? DisplayName { get; init; }
}
