namespace Entity;

public sealed class FeeReminderActivityProjection
{
    public FeeReminderActivityProjection() { }

    public int StudentId { get; init; }
    public string StudentName { get; init; } = string.Empty;
    public DateOnly BusinessDate { get; init; }
    public string Phase { get; init; } = string.Empty;
    public FeeReminderAttemptState State { get; init; }
}
