namespace Entity;

/// <summary>Carries a committed real-delivery claim and its consent snapshot so the recipient is decrypted outside the lock.</summary>
public sealed class FeeReminderDispatchClaim
{
    public FeeReminderDispatchClaim(long simulationId, Guid deliveryReference, FeeReminderConsent consent)
    {
        SimulationId = simulationId;
        DeliveryReference = deliveryReference;
        Consent = consent;
    }

    public long SimulationId { get; }
    public Guid DeliveryReference { get; }
    public FeeReminderConsent Consent { get; }
}
