namespace Entity;

public sealed class CashClosing
{
    public CashClosing() { }

    public int GymId { get; set; }
    public DateOnly BusinessDate { get; set; }
    public Guid RequestKey { get; set; }
    public string ClosedBy { get; set; } = string.Empty;
    public DateTimeOffset ClosedAt { get; set; }
    public long ExpectedCashCents { get; set; }
    public long CountedCashCents { get; set; }
    public string? Explanation { get; set; }
    public List<CashClosingMethod> Methods { get; } = [];
}
