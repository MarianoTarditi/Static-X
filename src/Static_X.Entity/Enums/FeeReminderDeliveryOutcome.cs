namespace Entity;

/// <summary>Classifies one provider request; acceptance is never proof of delivery.</summary>
public enum FeeReminderDeliveryOutcome
{
    Accepted = 1,
    Rejected = 2,
    Ambiguous = 3,

    /// <summary>The provider refused authentication, authorization or throughput; nothing was accepted, so the attempt is provably unsent.</summary>
    ProviderUnavailable = 4
}
