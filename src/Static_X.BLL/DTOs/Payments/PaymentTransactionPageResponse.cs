namespace BLL.DTOs.Payments;

/// <summary>Returns the requested page, total count and filter-wide valid/void totals of matching gym transactions.</summary>
public sealed class PaymentTransactionPageResponse
{
    public IReadOnlyList<PaymentTransactionResponse> Items { get; }
    public int Page { get; }
    public int PageSize { get; }
    public int TotalCount { get; }
    /// <summary>Non-voided rows matching every filter, across all pages.</summary>
    public int ValidCount { get; }
    /// <summary>Sum in ARS cents of non-voided rows matching every filter.</summary>
    public long ValidCents { get; }
    /// <summary>Voided rows matching every filter, across all pages.</summary>
    public int VoidCount { get; }
    /// <summary>Original sum in ARS cents of voided rows matching every filter.</summary>
    public long VoidCents { get; }

    public PaymentTransactionPageResponse(IReadOnlyList<PaymentTransactionResponse> items, int page, int pageSize, int totalCount,
        int validCount, long validCents, int voidCount, long voidCents)
    {
        Items = items;
        Page = page;
        PageSize = pageSize;
        TotalCount = totalCount;
        ValidCount = validCount;
        ValidCents = validCents;
        VoidCount = voidCount;
        VoidCents = voidCents;
    }
}
