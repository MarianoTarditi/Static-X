namespace BLL.DTOs.Accounts;

/// <summary>Returns the persisted first and last name of a person.</summary>
public sealed class PersonNameResponse
{
    public PersonNameResponse(string firstName, string lastName)
    {
        FirstName = firstName;
        LastName = lastName;
    }

    public string FirstName { get; }

    public string LastName { get; }
}
