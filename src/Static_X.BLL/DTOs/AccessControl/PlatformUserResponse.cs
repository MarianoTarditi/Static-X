namespace BLL.DTOs.AccessControl;

/// <summary>A person account as shown to platform administrators, without credentials.</summary>
public sealed class PlatformUserResponse
{
    public string AccountId { get; }
    public string Email { get; }
    public string FirstName { get; }
    public string LastName { get; }
    public bool IsEnabled { get; }
    public bool EmailConfirmed { get; }
    public bool IsPlatformAdministrator { get; }
    public bool IsSelf { get; }
    public IReadOnlyList<PlatformUserMembershipResponse> Memberships { get; }

    public PlatformUserResponse(string accountId, string email, string firstName, string lastName, bool isEnabled, bool emailConfirmed,
        bool isPlatformAdministrator, bool isSelf, IReadOnlyList<PlatformUserMembershipResponse> memberships)
    {
        AccountId = accountId;
        Email = email;
        FirstName = firstName;
        LastName = lastName;
        IsEnabled = isEnabled;
        EmailConfirmed = emailConfirmed;
        IsPlatformAdministrator = isPlatformAdministrator;
        IsSelf = isSelf;
        Memberships = memberships;
    }
}
