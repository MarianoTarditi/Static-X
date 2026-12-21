namespace Entity;

// Membership state is independent of credentials and confers no authority without live session validation.
public sealed class GymMembership
{
    public string AccountId { get; set; } = string.Empty;
    public int GymId { get; set; }
    public AccountRole Role { get; set; } = null!;
    public bool IsEnabled { get; set; }
    public bool IsAccepted { get; set; }
    public bool IsBlocked { get; set; }
    // UTC moment the membership was administratively blocked; null while unblocked or blocked before tracking existed.
    public DateTime? BlockedAt { get; set; }
    public bool StudentAccessSuspended { get; set; }
    public Guid Revision { get; set; } = Guid.NewGuid();

    public GymMembership()
    {
    }
}
