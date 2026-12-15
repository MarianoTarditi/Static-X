namespace Entity;

/// <summary>Records one reminder delivery attempt without contact data; a started attempt is never resent.</summary>
public sealed class FeeReminderAttempt
{
    /// <summary>Assigns the random opaque reference that a provider may echo back for this attempt.</summary>
    public FeeReminderAttempt()
    {
        DeliveryReference = Guid.NewGuid();
    }

    public long SimulationId { get; set; }
    public FeeReminderSimulation Simulation { get; set; } = null!;
    public long PaymentId { get; set; }
    public string VerificationBinding { get; set; } = string.Empty;
    public FeeReminderAttemptState State { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public Guid DeliveryReference { get; set; }
    public string? SenderWabaId { get; set; }
    public string? SenderPhoneNumberId { get; set; }
    public string? ProviderMessageId { get; set; }
    public string? StatusMessageId { get; set; }
    public FeeReminderDeliveryEvidence DeliveryEvidence { get; set; }
    public bool StatusConflict { get; set; }
}
