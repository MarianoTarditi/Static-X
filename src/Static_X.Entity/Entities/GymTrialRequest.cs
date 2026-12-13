namespace Entity;

public sealed class GymTrialRequest
{
    public GymTrialRequest() { }

    public Guid Id { get; init; }
    public string GymName { get; init; } = string.Empty;
    public string WhatsApp { get; init; } = string.Empty;
    public DateTime CreatedAtUtc { get; init; }
}
