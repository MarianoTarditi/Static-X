namespace Entity;

/// <summary>Safe fields of a person account for platform administration, without credentials.</summary>
public sealed class PlatformPersonProjection
{
    public string AccountId { get; }
    public string Email { get; }
    public string FirstName { get; }
    public string LastName { get; }
    public bool IsEnabled { get; }
    public bool EmailConfirmed { get; }
    public bool IsPlatformAdministrator { get; }
    public IReadOnlyList<PlatformPersonMembership> Memberships { get; }

    public PlatformPersonProjection(string accountId, string email, string firstName, string lastName, bool isEnabled,
        bool emailConfirmed, bool isPlatformAdministrator, IReadOnlyList<PlatformPersonMembership> memberships)
    {
        AccountId = accountId;
        Email = email;
        FirstName = firstName;
        LastName = lastName;
        IsEnabled = isEnabled;
        EmailConfirmed = emailConfirmed;
        IsPlatformAdministrator = isPlatformAdministrator;
        Memberships = memberships;
    }
}
