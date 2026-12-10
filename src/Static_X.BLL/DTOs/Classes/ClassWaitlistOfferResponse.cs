namespace BLL.DTOs.Classes;

/// <summary>Contains only the caller's exact live offer and its exclusive UTC deadline.</summary>
public sealed class ClassWaitlistOfferResponse
{
    public ClassWaitlistOfferResponse(Guid offerId, DateTimeOffset expiresAt)
    {
        OfferId = offerId;
        ExpiresAt = expiresAt;
    }

    public Guid OfferId { get; }
    public DateTimeOffset ExpiresAt { get; }
}
