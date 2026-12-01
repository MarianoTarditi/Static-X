namespace BLL.DTOs.Gyms;

/// <summary>Safe administrator identity and explicit membership access state.</summary>
public sealed class GymAdministratorResponse
{
    public string AccountId { get; }
    public int GymId { get; }
    public string Email { get; }
    public bool EmailConfirmed { get; }
    public bool IsAccepted { get; }
    public bool IsEnabled { get; }
    public bool IsBlocked { get; }

    public GymAdministratorResponse(string accountId, int gymId, string email, bool emailConfirmed,
        bool isAccepted, bool isEnabled, bool isBlocked)
    {
        AccountId = accountId;
        GymId = gymId;
        Email = email;
        EmailConfirmed = emailConfirmed;
        IsAccepted = isAccepted;
        IsEnabled = isEnabled;
        IsBlocked = isBlocked;
    }
}
