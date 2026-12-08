namespace BLL.DTOs.Classes;

/// <summary>Exposes immutable validated provider identifiers without leaking persistence entities through transport contracts.</summary>
public sealed class ClassWaitlistDispatchSendingIdentity
{
    public string WabaId { get; }
    public string PhoneNumberId { get; }

    public ClassWaitlistDispatchSendingIdentity(string wabaId, string phoneNumberId)
    {
        if (!Valid(wabaId) || !Valid(phoneNumberId)) throw new ArgumentException("Invalid dispatch sending identity.");
        WabaId = wabaId;
        PhoneNumberId = phoneNumberId;
    }

    private static bool Valid(string value) => value is { Length: > 0 and <= 32 } && value.All(c => c is >= '0' and <= '9');
}
