namespace Entity;

/// <summary>A gym membership of a person as shown to platform administrators.</summary>
public sealed class PlatformPersonMembership
{
    public int GymId { get; }
    public string GymName { get; }
    public AccountRole Role { get; }
    public bool IsEnabled { get; }
    public bool IsBlocked { get; }

    public PlatformPersonMembership(int gymId, string gymName, AccountRole role, bool isEnabled, bool isBlocked)
    {
        GymId = gymId;
        GymName = gymName;
        Role = role;
        IsEnabled = isEnabled;
        IsBlocked = isBlocked;
    }
}
