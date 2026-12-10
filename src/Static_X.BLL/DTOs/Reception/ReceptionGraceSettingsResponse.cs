namespace BLL.DTOs.Reception;

/// <summary>Returns the selected gym's reception grace period.</summary>
public sealed class ReceptionGraceSettingsResponse
{
    public ReceptionGraceSettingsResponse(int graceDays, int warningDays)
    {
        GraceDays = graceDays;
        WarningDays = warningDays;
    }

    public int GraceDays { get; }
    public int WarningDays { get; }
}
