namespace BLL.DTOs.Payments;

/// <summary>Exposes the validated provider sending pair that is frozen on each started reminder dispatch.</summary>
public sealed class FeeReminderSendingIdentity
{
    public FeeReminderSendingIdentity(string wabaId, string phoneNumberId)
    {
        if (!Valid(wabaId) || !Valid(phoneNumberId)) throw new ArgumentException("Invalid reminder sending identity.");
        WabaId = wabaId;
        PhoneNumberId = phoneNumberId;
    }

    public string WabaId { get; }
    public string PhoneNumberId { get; }

    private static bool Valid(string value) => value is { Length: > 0 and <= 32 } && value.All(c => c is >= '0' and <= '9');
}
