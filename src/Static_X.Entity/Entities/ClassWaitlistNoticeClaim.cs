namespace Entity;

/// <summary>Carries only opaque notice identity and its current processing fence.</summary>
public sealed class ClassWaitlistNoticeClaim
{
    public int GymId { get; }
    public Guid OfferId { get; }
    public Guid LeaseId { get; }

    public ClassWaitlistNoticeClaim(int gymId, Guid offerId, Guid leaseId)
    {
        GymId = gymId;
        OfferId = offerId;
        LeaseId = leaseId;
    }
}
