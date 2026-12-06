namespace Entity;

public sealed class ClassEnrolleeProjection
{
    public ClassEnrolleeProjection(string firstName, string lastName)
    {
        FirstName = firstName;
        LastName = lastName;
    }

    public string FirstName { get; }
    public string LastName { get; }
}
