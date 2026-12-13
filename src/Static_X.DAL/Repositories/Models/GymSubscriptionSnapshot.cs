using Entity;

namespace DAL.Repositories.Models;

public sealed class GymSubscriptionSnapshot
{
    public Gym Gym { get; }
    public GymSubscription Subscription { get; }
    public IReadOnlyList<GymSubscriptionEntry> Entries { get; }
    public bool HasAdmittedAdministrator { get; }
    public long ChargeTotalCents { get; }
    public long PaymentTotalCents { get; }
    public int TotalCount { get; }
    public DateTime? LastRecordedAtUtc { get; }
    public string? SuspensionActorId { get; }
    public long AnnualPaymentCents { get; }
    public int AnnualPaymentCount { get; }

    public GymSubscriptionSnapshot(Gym gym, GymSubscription subscription,
        IReadOnlyList<GymSubscriptionEntry> entries, bool hasAdmittedAdministrator,
        long chargeTotalCents, long paymentTotalCents, int totalCount, DateTime? lastRecordedAtUtc, string? suspensionActorId = null,
        long annualPaymentCents = 0, int annualPaymentCount = 0)
    {
        Gym = gym;
        Subscription = subscription;
        Entries = entries;
        HasAdmittedAdministrator = hasAdmittedAdministrator;
        ChargeTotalCents = chargeTotalCents;
        PaymentTotalCents = paymentTotalCents;
        TotalCount = totalCount;
        LastRecordedAtUtc = lastRecordedAtUtc;
        SuspensionActorId = suspensionActorId;
        AnnualPaymentCents = annualPaymentCents;
        AnnualPaymentCount = annualPaymentCount;
    }
}
