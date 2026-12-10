namespace BLL.DTOs.Payments;

/// <summary>Returns an immutable cash closing in ARS cents.</summary>
public sealed class CashClosingResponse
{
    public CashClosingResponse(DateOnly businessDate, string closedBy, DateTimeOffset closedAt, long expectedCashCents,
        long countedCashCents, string? explanation, IReadOnlyList<PaymentCollectionMethodResponse> methods)
    {
        BusinessDate = businessDate;
        ClosedBy = closedBy;
        ClosedAt = closedAt;
        ExpectedCashCents = expectedCashCents;
        CountedCashCents = countedCashCents;
        Explanation = explanation;
        Methods = methods;
    }

    public DateOnly BusinessDate { get; }
    public string ClosedBy { get; }
    public DateTimeOffset ClosedAt { get; }
    public long ExpectedCashCents { get; }
    public long CountedCashCents { get; }
    public long DifferenceCents => CountedCashCents - ExpectedCashCents;
    public string? Explanation { get; }
    public IReadOnlyList<PaymentCollectionMethodResponse> Methods { get; }
    public long TotalCollectedCents => Methods.Sum(method => method.ValidCents);
}
