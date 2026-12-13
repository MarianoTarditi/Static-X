namespace BLL.DTOs.Gyms;

/// <summary>Current subscription status and a bounded page of immutable ledger facts.</summary>
public sealed class GymSubscriptionResponse
{
    public int GymId { get; }
    public string Status { get; }
    public long MonthlyPriceCents { get; }
    public long DebtCents { get; }
    public DateTimeOffset? EffectivePeriodEnd { get; }
    public bool HasAdmittedAdministrator { get; }
    public DateTimeOffset? EstimatedInitialPeriodStart { get; }
    public DateTimeOffset? EstimatedInitialPeriodEnd { get; }
    public DateTimeOffset? SuspendedAt { get; }
    public string? SuspensionActorId { get; }
    public int? PausedDays { get; }
    public DateTimeOffset? EstimatedResumedPeriodEnd { get; }
    public IReadOnlyList<GymSubscriptionEntryResponse> Items { get; }
    public int TotalCount { get; }
    public int Page { get; }
    public int PageSize { get; }
    public int PaymentYear { get; }
    public long AnnualPaymentCents { get; }
    public int AnnualPaymentCount { get; }

    public GymSubscriptionResponse(int gymId, string status, long monthlyPriceCents, long debtCents,
        DateTimeOffset? effectivePeriodEnd, IReadOnlyList<GymSubscriptionEntryResponse> items, int totalCount, int page, int pageSize,
        DateTimeOffset? suspendedAt = null, string? suspensionActorId = null, int? pausedDays = null, DateTimeOffset? estimatedResumedPeriodEnd = null,
        bool hasAdmittedAdministrator = false, DateTimeOffset? estimatedInitialPeriodStart = null, DateTimeOffset? estimatedInitialPeriodEnd = null,
        int paymentYear = 0, long annualPaymentCents = 0, int annualPaymentCount = 0)
    {
        GymId = gymId;
        Status = status;
        MonthlyPriceCents = monthlyPriceCents;
        DebtCents = debtCents;
        EffectivePeriodEnd = effectivePeriodEnd;
        HasAdmittedAdministrator = hasAdmittedAdministrator;
        EstimatedInitialPeriodStart = estimatedInitialPeriodStart;
        EstimatedInitialPeriodEnd = estimatedInitialPeriodEnd;
        SuspendedAt = suspendedAt;
        SuspensionActorId = suspensionActorId;
        PausedDays = pausedDays;
        EstimatedResumedPeriodEnd = estimatedResumedPeriodEnd;
        Items = items;
        TotalCount = totalCount;
        Page = page;
        PageSize = pageSize;
        PaymentYear = paymentYear;
        AnnualPaymentCents = annualPaymentCents;
        AnnualPaymentCount = annualPaymentCount;
    }
}
