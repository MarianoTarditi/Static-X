namespace BLL.DTOs.Payments;

/// <summary>Defines bounded pagination for payments registered during the current business day.</summary>
public sealed class RecentPaymentRequest
{
    public RecentPaymentRequest() { }

    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 5;
}
