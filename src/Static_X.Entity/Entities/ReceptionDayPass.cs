namespace Entity;

public sealed class ReceptionDayPass
{
    public long Id { get; set; }
    public int GymId { get; set; }
    public int StudentId { get; set; }
    public DateOnly BusinessDate { get; set; }
    public long AmountCents { get; set; }
    public PaymentMethod Method { get; set; }
    public Guid RequestId { get; set; }
    public string ActorId { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}
