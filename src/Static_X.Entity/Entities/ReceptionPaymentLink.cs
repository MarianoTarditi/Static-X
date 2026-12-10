namespace Entity;

public sealed class ReceptionPaymentLink
{
    public ReceptionPaymentLink() { }

    public long AttemptId { get; set; }
    public long PaymentId { get; set; }
    public int GymId { get; set; }
    public int StudentId { get; set; }
    public string LinkedBy { get; set; } = string.Empty;
    public DateTimeOffset LinkedAt { get; set; }
    public ReceptionAttempt Attempt { get; set; } = null!;
    public Payment Payment { get; set; } = null!;
}
