namespace Entity;

public sealed class CashClosingMethod
{
    public CashClosingMethod() { }

    public int GymId { get; set; }
    public DateOnly BusinessDate { get; set; }
    public PaymentMethod Method { get; set; } = null!;
    public int ValidCount { get; set; }
    public long ValidCents { get; set; }
    public int VoidCount { get; set; }
    public long VoidCents { get; set; }
}
