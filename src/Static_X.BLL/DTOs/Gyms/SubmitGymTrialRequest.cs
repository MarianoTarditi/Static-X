namespace BLL.DTOs.Gyms;

public sealed class SubmitGymTrialRequest
{
    public SubmitGymTrialRequest() { }

    public Guid Key { get; init; }
    public string? GymName { get; init; }
    public string? WhatsApp { get; init; }
}
