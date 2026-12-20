namespace BLL.DTOs.Reception;

/// <summary>Sets how many days before coverage ends reception warns that the fee is about to expire.</summary>
public sealed class ReceptionWarningSettingsRequest
{
    public ReceptionWarningSettingsRequest() { }

    public int? WarningDays { get; set; }
}
