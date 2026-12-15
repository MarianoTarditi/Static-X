namespace Entity;

public sealed class FeeReminderAttempt
{
    public FeeReminderAttempt() { }

    public long SimulationId { get; set; }
    public FeeReminderSimulation Simulation { get; set; } = null!;
    public long PaymentId { get; set; }
    public string VerificationBinding { get; set; } = string.Empty;
    public FeeReminderAttemptState State { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
}
