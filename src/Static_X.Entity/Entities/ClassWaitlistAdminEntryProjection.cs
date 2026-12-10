namespace Entity;

public sealed class ClassWaitlistAdminEntryProjection
{
    public ClassWaitlistAdminEntryProjection(Guid entryId, string firstName, string lastName)
    {
        EntryId = entryId;
        FirstName = firstName;
        LastName = lastName;
    }

    public Guid EntryId { get; }
    public string FirstName { get; }
    public string LastName { get; }
}
