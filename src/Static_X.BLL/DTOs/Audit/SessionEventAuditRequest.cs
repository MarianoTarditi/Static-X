namespace BLL.DTOs.Audit;

/// <summary>Filters the session event log; without dates it covers the last thirty days up to today.</summary>
public sealed class SessionEventAuditRequest
{
    public SessionEventAuditRequest() { }

    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public string? User { get; set; }
    public int? Event { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}
