namespace BLL.DTOs.Classes;

/// <summary>Carries bounded authenticated provider evidence, never a recipient address or authorization claim.</summary>
public sealed class ClassWaitlistDispatchStatusRequest
{
    public Guid AttemptId { get; }
    public string WabaId { get; }
    public string PhoneNumberId { get; }
    public string MessageId { get; }
    public string Status { get; }

    public ClassWaitlistDispatchStatusRequest(Guid attemptId, string wabaId, string phoneNumberId, string messageId, string status)
    {
        AttemptId = attemptId;
        WabaId = wabaId;
        PhoneNumberId = phoneNumberId;
        MessageId = messageId;
        Status = status;
    }
}
