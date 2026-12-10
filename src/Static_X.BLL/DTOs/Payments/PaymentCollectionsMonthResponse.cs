namespace BLL.DTOs.Payments;

/// <summary>Reports a calendar month clipped to the requested range.</summary>
public sealed class PaymentCollectionsMonthResponse
{
    public DateOnly From { get; }
    public DateOnly To { get; }
    public long TotalCents { get; }
    public IReadOnlyList<PaymentCollectionMethodResponse> Methods { get; }

    public PaymentCollectionsMonthResponse(DateOnly from, DateOnly to, IReadOnlyList<PaymentCollectionMethodResponse> methods)
    {
        From = from;
        To = to;
        Methods = methods;
        TotalCents = methods.Sum(method => method.ValidCents);
    }
}
