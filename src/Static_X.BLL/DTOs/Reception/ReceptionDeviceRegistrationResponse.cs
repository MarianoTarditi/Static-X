namespace BLL.DTOs.Reception;

/// <summary>Returns the new device identifier and its one-time credential.</summary>
public sealed class ReceptionDeviceRegistrationResponse
{
    public Guid Id { get; }
    public string Token { get; }

    public ReceptionDeviceRegistrationResponse(Guid id, string token)
    {
        Id = id;
        Token = token;
    }
}
