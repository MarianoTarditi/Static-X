namespace BLL.DTOs.Payments;

/// <summary>Confirms the counted cash against the expected cash shown in the preview.</summary>
public sealed class CashClosingRequest
{
    public CashClosingRequest() { }

    public Guid RequestKey { get; set; }
    public DateOnly BusinessDate { get; set; }
    public long? ExpectedCashCents { get; set; }
    public long? CountedCashCents { get; set; }
    public string? Explanation { get; set; }
}
