namespace BLL.DTOs.Reception;

/// <summary>Returns the selected gym's reception expiry warning window.</summary>
public sealed class ReceptionWarningSettingsResponse
{
    public ReceptionWarningSettingsResponse(int warningDays)
    {
        WarningDays = warningDays;
    }

    public int WarningDays { get; }
}
