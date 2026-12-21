namespace BLL.DTOs.Accounts;

/// <summary>Carries the required first and last name of a person.</summary>
public sealed class PersonNameRequest
{
    public PersonNameRequest() { }

    public PersonNameRequest(string? firstName, string? lastName)
    {
        FirstName = firstName;
        LastName = lastName;
    }

    public string? FirstName { get; init; }

    public string? LastName { get; init; }
}
