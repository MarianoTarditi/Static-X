namespace Entity;

/// <summary>Stores the private logo independently of ordinary gym queries.</summary>
public sealed class GymLogo
{
    public int GymId { get; init; }
    public required string MediaType { get; init; }
    public required byte[] Content { get; init; }
}
