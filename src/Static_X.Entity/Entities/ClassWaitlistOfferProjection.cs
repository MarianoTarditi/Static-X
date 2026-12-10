namespace Entity;

public sealed class ClassWaitlistOfferProjection
{
    public ClassWaitlistOfferProjection(Guid offerId, DateTimeOffset expiresAt)
    {
        OfferId = offerId;
        ExpiresAt = expiresAt;
    }

    public Guid OfferId { get; }
    public DateTimeOffset ExpiresAt { get; }
}
