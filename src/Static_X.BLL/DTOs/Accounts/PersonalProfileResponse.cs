namespace BLL.DTOs.Accounts;

/// <summary>Contains the personal display name and person names independently of gym membership.</summary>
public sealed class PersonalProfileResponse
{
    public PersonalProfileResponse(string? displayName)
        : this(displayName, string.Empty, string.Empty)
    {
    }

    public PersonalProfileResponse(string? displayName, string firstName, string lastName)
    {
        DisplayName = displayName;
        FirstName = firstName;
        LastName = lastName;
    }

    public string? DisplayName { get; }

    public string FirstName { get; }

    public string LastName { get; }
}
