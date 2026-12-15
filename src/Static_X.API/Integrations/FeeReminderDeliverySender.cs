namespace Static_X.API.Integrations;

/// <summary>Binds one gym to the configured WhatsApp Business account and phone number that send its reminders.</summary>
public sealed class FeeReminderDeliverySender
{
    public FeeReminderDeliverySender(int gymId, string wabaId, string phoneNumberId)
    {
        GymId = gymId;
        WabaId = wabaId;
        PhoneNumberId = phoneNumberId;
    }

    public int GymId { get; }
    public string WabaId { get; }
    public string PhoneNumberId { get; }
}
