namespace Entity;

public sealed class ReceptionVisit
{
    public long OpeningAttemptId { get; set; }
    public int GymId { get; set; }
    public int StudentId { get; set; }
    public string? ExitedBy { get; set; }
    public DateTimeOffset? ExitedAt { get; set; }
    public ReceptionAttempt OpeningAttempt { get; set; } = null!;
}
