namespace BLL.DTOs.Audit;

/// <summary>Filters the sessions report; without dates it covers the last thirty days up to today.</summary>
public sealed class SessionAuditRequest
{
    public SessionAuditRequest() { }

    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public string? User { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}
