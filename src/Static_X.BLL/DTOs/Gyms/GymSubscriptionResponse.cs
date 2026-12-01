namespace BLL.DTOs.Gyms;

/// <summary>Current subscription status and a bounded page of immutable ledger facts.</summary>
public sealed class GymSubscriptionResponse
{
    public int GymId { get; }
    public string Status { get; }
    public long MonthlyPriceCents { get; }
    public long DebtCents { get; }
    public DateTimeOffset? EffectivePeriodEnd { get; }
    public IReadOnlyList<GymSubscriptionEntryResponse> Items { get; }
    public int TotalCount { get; }
    public int Page { get; }
    public int PageSize { get; }

    public GymSubscriptionResponse(int gymId, string status, long monthlyPriceCents, long debtCents,
        DateTimeOffset? effectivePeriodEnd, IReadOnlyList<GymSubscriptionEntryResponse> items, int totalCount, int page, int pageSize)
    {
        GymId = gymId;
        Status = status;
        MonthlyPriceCents = monthlyPriceCents;
        DebtCents = debtCents;
        EffectivePeriodEnd = effectivePeriodEnd;
        Items = items;
        TotalCount = totalCount;
        Page = page;
        PageSize = pageSize;
    }
}
