namespace BLL.DTOs.Payments;

/// <summary>Specifies a page of completed cash closings.</summary>
public sealed class CashClosingHistoryRequest
{
    public CashClosingHistoryRequest() { }

    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}
