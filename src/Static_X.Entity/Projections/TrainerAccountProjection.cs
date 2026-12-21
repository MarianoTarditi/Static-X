namespace Entity;

/// <summary>Contains only the account fields needed for internal Trainer administration reads.</summary>
public sealed class TrainerAccountProjection
{
    public int AssignedStudentCount { get; }
    public bool IsAccepted { get; }
    public bool IsBlocked { get; }
    public string AccountId { get; }
    public string Email { get; }
    public bool IsEnabled { get; }
    public bool EmailConfirmed { get; }
    public DateTime? ActivatedAt { get; }
    public DateTime? LastInvitedAt { get; }
    public DateTime? DeactivatedAt { get; }
    public string FirstName { get; }
    public string LastName { get; }

    public TrainerAccountProjection(string accountId, string email, bool isEnabled, bool emailConfirmed, DateTime? activatedAt = null, DateTime? lastInvitedAt = null, DateTime? deactivatedAt = null, string firstName = "", string lastName = "", int assignedStudentCount = 0, bool isAccepted = false, bool isBlocked = false)
    {
        AssignedStudentCount = assignedStudentCount;
        IsAccepted = isAccepted;
        IsBlocked = isBlocked;
        FirstName = firstName;
        LastName = lastName;
        AccountId = accountId;
        Email = email;
        IsEnabled = isEnabled;
        EmailConfirmed = emailConfirmed;
        ActivatedAt = activatedAt;
        LastInvitedAt = lastInvitedAt;
        DeactivatedAt = deactivatedAt;
    }
}
