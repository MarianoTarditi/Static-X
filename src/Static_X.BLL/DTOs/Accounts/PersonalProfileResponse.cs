namespace BLL.DTOs.Accounts;

/// <summary>Contains the person's first and last name independently of gym membership.</summary>
public sealed class PersonalProfileResponse
{
    public PersonalProfileResponse(string firstName, string lastName)
    {
        FirstName = firstName;
        LastName = lastName;
    }

    public string FirstName { get; }

    public string LastName { get; }
}
