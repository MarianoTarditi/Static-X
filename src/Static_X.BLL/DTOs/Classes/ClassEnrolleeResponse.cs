namespace BLL.DTOs.Classes;

public sealed class ClassEnrolleeResponse
{
    public ClassEnrolleeResponse(string firstName, string lastName)
    {
        FirstName = firstName;
        LastName = lastName;
    }

    public string FirstName { get; }
    public string LastName { get; }
}
