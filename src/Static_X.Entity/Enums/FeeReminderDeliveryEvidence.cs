namespace Entity;

/// <summary>Accumulates provider status facts for a reminder attempt; later callbacks never erase earlier facts.</summary>
[Flags]
public enum FeeReminderDeliveryEvidence
{
    None = 0,
    Sent = 1,
    Delivered = 2,
    Read = 4,
    Failed = 8
}
