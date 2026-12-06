namespace BLL.DTOs.Classes;

public sealed class ClassWaitlistAssignmentRequest
{
    public ClassWaitlistAssignmentRequest(Guid expectedEntryId)
    {
        ExpectedEntryId = expectedEntryId;
    }

    public Guid ExpectedEntryId { get; }
}
