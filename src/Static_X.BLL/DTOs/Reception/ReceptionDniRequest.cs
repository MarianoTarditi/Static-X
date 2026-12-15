namespace BLL.DTOs.Reception;

/// <summary>Identifies the student for an online check-in.</summary>
public sealed class ReceptionDniRequest
{
    public ReceptionDniRequest() { }

    public required string Dni { get; init; }
}
