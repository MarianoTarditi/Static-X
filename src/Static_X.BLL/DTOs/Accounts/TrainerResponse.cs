namespace BLL.DTOs.Accounts;

/// <summary>Exposes only the Trainer identifier, email, name and administrative state.</summary>
public sealed class TrainerResponse
{
    public int AssignedStudentCount { get; }
    public bool IsAccepted { get; }
    public bool IsBlocked { get; }
    public string AccountId { get; }
    public string Email { get; }
    public bool IsEnabled { get; }
    public bool EmailConfirmed { get; }
    public DateTimeOffset? ActivatedAt { get; }
    public DateTimeOffset? LastInvitedAt { get; }
    public DateTimeOffset? DeactivatedAt { get; }
    public string FirstName { get; }
    public string LastName { get; }

    public TrainerResponse(string accountId, string email, bool isEnabled, bool emailConfirmed, DateTimeOffset? activatedAt = null, DateTimeOffset? lastInvitedAt = null, DateTimeOffset? deactivatedAt = null, string firstName = "", string lastName = "", int assignedStudentCount = 0, bool isAccepted = false, bool isBlocked = false)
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
