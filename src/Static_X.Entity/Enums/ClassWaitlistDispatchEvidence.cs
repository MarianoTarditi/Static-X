namespace Entity;

/// <summary>Accumulates independent delivery facts without allowing later events to erase earlier evidence.</summary>
[Flags]
public enum ClassWaitlistDispatchEvidence
{
    None = 0,
    Sent = 1,
    Delivered = 2,
    Read = 4,
    Failed = 8
}
