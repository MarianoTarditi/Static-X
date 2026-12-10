namespace Entity;

public sealed class GymSetupProgress
{
    public int GymId { get; set; }
    public string Step { get; set; } = "Profile";
    public DateTimeOffset UpdatedAt { get; set; }
}
