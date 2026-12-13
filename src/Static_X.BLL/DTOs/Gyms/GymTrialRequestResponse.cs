namespace BLL.DTOs.Gyms;

public sealed class GymTrialRequestResponse
{
    public GymTrialRequestResponse(Guid id, string gymName, string whatsApp, DateTimeOffset createdAt)
    {
        Id = id;
        GymName = gymName;
        WhatsApp = whatsApp;
        CreatedAt = createdAt;
    }

    public Guid Id { get; }
    public string GymName { get; }
    public string WhatsApp { get; }
    public DateTimeOffset CreatedAt { get; }
}
