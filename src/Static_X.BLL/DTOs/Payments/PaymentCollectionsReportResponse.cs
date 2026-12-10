namespace BLL.DTOs.Payments;

/// <summary>Compares equal receipt-date periods and supplies the current period's monthly series.</summary>
public sealed class PaymentCollectionsReportResponse
{
    public PaymentCollectionResponse Current { get; }
    public PaymentCollectionResponse Previous { get; }
    public long CollectedCentsChange { get; }
    public IReadOnlyList<PaymentCollectionsMonthResponse> Months { get; }

    public PaymentCollectionsReportResponse(PaymentCollectionResponse current, PaymentCollectionResponse previous,
        long collectedCentsChange, IReadOnlyList<PaymentCollectionsMonthResponse> months)
    {
        Current = current;
        Previous = previous;
        CollectedCentsChange = collectedCentsChange;
        Months = months;
    }
}
