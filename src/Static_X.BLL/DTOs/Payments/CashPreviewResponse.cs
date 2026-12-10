namespace BLL.DTOs.Payments;

/// <summary>Contains expected cash and registration totals for one business day, in ARS cents.</summary>
public sealed class CashPreviewResponse
{
    public CashPreviewResponse(DateOnly businessDate, IReadOnlyList<PaymentCollectionMethodResponse> methods, long expectedCashCents)
    {
        BusinessDate = businessDate;
        Methods = methods;
        ExpectedCashCents = expectedCashCents;
    }

    public DateOnly BusinessDate { get; }
    public IReadOnlyList<PaymentCollectionMethodResponse> Methods { get; }
    public long ExpectedCashCents { get; }
    public long TotalCollectedCents => Methods.Sum(method => method.ValidCents);
}
