namespace BLL.DTOs.Payments;

public sealed class FeeReminderVerificationRequest
{
    public FeeReminderVerificationRequest() { }

    public string? Phone { get; init; }
}
