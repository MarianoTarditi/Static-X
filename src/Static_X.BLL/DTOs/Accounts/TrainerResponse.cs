namespace BLL.DTOs.Accounts;

/// <summary>Exposes only the Trainer identifier, email and administrative state.</summary>
public sealed class TrainerResponse
{
    public string AccountId { get; }
    public string Email { get; }
    public bool IsEnabled { get; }
    public bool EmailConfirmed { get; }
    public DateTimeOffset? ActivatedAt { get; }
    public DateTimeOffset? LastInvitedAt { get; }
    public DateTimeOffset? DeactivatedAt { get; }

    public TrainerResponse(string accountId, string email, bool isEnabled, bool emailConfirmed, DateTimeOffset? activatedAt = null, DateTimeOffset? lastInvitedAt = null, DateTimeOffset? deactivatedAt = null)
    {
        AccountId = accountId;
        Email = email;
        IsEnabled = isEnabled;
        EmailConfirmed = emailConfirmed;
        ActivatedAt = activatedAt;
        LastInvitedAt = lastInvitedAt;
        DeactivatedAt = deactivatedAt;
    }
}
