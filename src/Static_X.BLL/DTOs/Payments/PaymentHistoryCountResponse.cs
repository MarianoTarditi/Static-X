namespace BLL.DTOs.Payments;

/// <summary>Returns the size of the authenticated Student's own payment history.</summary>
public sealed class PaymentHistoryCountResponse
{
    public int TotalCount { get; }
    public PaymentHistoryCountResponse(int totalCount) { TotalCount = totalCount; }
}
