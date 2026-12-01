namespace Entity;

public sealed class MembershipOption
{
    public int GymId { get; }
    public string GymName { get; }
    public AccountRole Role { get; }

    public MembershipOption(int gymId, string gymName, AccountRole role)
    {
        GymId = gymId;
        GymName = gymName;
        Role = role;
    }
}
