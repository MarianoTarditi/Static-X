namespace BLL.DTOs.Audit;

/// <summary>Filters the fee collection audit report; without dates it covers the last thirty days up to today.</summary>
public sealed class PaymentAuditRequest
{
    public PaymentAuditRequest() { }

    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public string? Student { get; set; }
    public string? User { get; set; }
    public int? Event { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}
