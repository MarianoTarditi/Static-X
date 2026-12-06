namespace BLL.DTOs.Reception;

public sealed class ReceptionPassResponse
{
    public string Pass { get; }
    public DateTimeOffset ExpiresAt { get; }

    public ReceptionPassResponse(string pass, DateTimeOffset expiresAt)
    {
        Pass = pass;
        ExpiresAt = expiresAt;
    }
}
