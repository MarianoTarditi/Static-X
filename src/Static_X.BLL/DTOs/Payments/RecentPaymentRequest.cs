namespace BLL.DTOs.Payments;

/// <summary>Defines bounded pagination for recent payment registrations within the selected scope.</summary>
public sealed class RecentPaymentRequest
{
    public RecentPaymentRequest() { }

    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 5;
    // "today" (default) limits to the current business day; "latest" spans every day.
    public string Scope { get; set; } = "today";
}
