namespace BLL.DTOs.Reception;

/// <summary>Supplies the disposition of a queued report.</summary>
public sealed class ReceptionOfflineReviewRequest
{
    public ReceptionOfflineReviewRequest() { }

    public string Disposition { get; init; } = string.Empty;
}
