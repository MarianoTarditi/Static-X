using Entity;

namespace DAL;

/// <summary>Stores a contact-free simulated notice and bounded recovery state.</summary>
public sealed class ClassWaitlistNotice
{
    public int GymId { get; set; }
    public Guid OfferId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset NextAttemptAt { get; set; }
    public int Attempts { get; set; }
    public ClassWaitlistNoticeState State { get; set; }
    public Guid? LeaseId { get; set; }
    public DateTimeOffset? LeaseExpiresAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public DateTimeOffset? DispatchStartedAt { get; set; }
    public string? ProviderMessageId { get; set; }
}
