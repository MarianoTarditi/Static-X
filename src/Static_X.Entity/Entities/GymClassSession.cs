namespace Entity;

public sealed class GymClassSession
{
    public Guid Id { get; set; }
    public int GymId { get; set; }
    public string TrainerAccountId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset EndsAt { get; set; }
    public int Capacity { get; set; }
    public string? Room { get; set; }
    public bool IsCancelled { get; set; }
    public Guid Revision { get; set; }

    public GymClassSession()
    {
    }
}
