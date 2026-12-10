using Entity;

namespace BLL.DTOs.Reception;

/// <summary>Confirms a quoted day pass amount and identifies a retriable sale.</summary>
public sealed class SellDayPassRequest
{
    public SellDayPassRequest() { }
    public Guid RequestId { get; init; }
    public long ExpectedAmountCents { get; init; }
    public PaymentMethod Method { get; init; }
}
