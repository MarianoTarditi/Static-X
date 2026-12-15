namespace BLL.DTOs.Payments;

/// <summary>Carries bounded authenticated provider status evidence, never a recipient address or authorization claim.</summary>
public sealed class FeeReminderDeliveryStatusRequest
{
    public FeeReminderDeliveryStatusRequest(Guid deliveryReference, string wabaId, string phoneNumberId, string messageId, string status)
    {
        DeliveryReference = deliveryReference;
        WabaId = wabaId;
        PhoneNumberId = phoneNumberId;
        MessageId = messageId;
        Status = status;
    }

    public Guid DeliveryReference { get; }
    public string WabaId { get; }
    public string PhoneNumberId { get; }
    public string MessageId { get; }
    public string Status { get; }
}
