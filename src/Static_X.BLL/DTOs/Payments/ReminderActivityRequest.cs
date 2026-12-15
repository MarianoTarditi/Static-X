namespace BLL.DTOs.Payments;

/// <summary>Specifies a page and optional status filter for local reminder attempts.</summary>
public sealed class ReminderActivityRequest
{
    public ReminderActivityRequest() { }

    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    public string? Status { get; set; }
}
