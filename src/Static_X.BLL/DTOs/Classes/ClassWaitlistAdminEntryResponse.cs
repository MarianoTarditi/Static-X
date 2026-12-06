namespace BLL.DTOs.Classes;

public sealed class ClassWaitlistAdminEntryResponse
{
    public ClassWaitlistAdminEntryResponse(Guid entryId, string firstName, string lastName)
    {
        EntryId = entryId;
        FirstName = firstName;
        LastName = lastName;
    }

    public Guid EntryId { get; }
    public string FirstName { get; }
    public string LastName { get; }
}
