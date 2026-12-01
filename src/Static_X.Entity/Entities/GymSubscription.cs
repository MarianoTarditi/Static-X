namespace Entity;

public sealed class GymSubscription
{
    public int GymId { get; set; }
    public Guid Revision { get; set; } = Guid.NewGuid();
    public long MonthlyPriceCents { get; set; }
    public DateTime? StartedAtUtc { get; set; }
    public DateTime? SuspendedAtUtc { get; set; }
    public long PausedTicks { get; set; }
    public int NextSequence { get; set; }
}
