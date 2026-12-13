namespace BLL.DTOs.Payments;

public sealed class FeeReminderConsentResponse
{
    public FeeReminderConsentResponse(DateTimeOffset? grantedAt, bool isVerified = false, bool isPending = false)
    {
        GrantedAt = grantedAt;
        IsVerified = isVerified;
        IsPending = isPending;
    }

    public bool Authorized => GrantedAt.HasValue;
    public DateTimeOffset? GrantedAt { get; }
    public bool IsVerified { get; }
    public bool IsPending { get; }
}
