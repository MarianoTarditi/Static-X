namespace BLL.DTOs.Reception;

/// <summary>Sets the number of reception grace days after coverage ends.</summary>
public sealed class ReceptionGraceSettingsRequest
{
    public ReceptionGraceSettingsRequest() { }

    public int? GraceDays { get; set; }
    public int? WarningDays { get; set; }
}
