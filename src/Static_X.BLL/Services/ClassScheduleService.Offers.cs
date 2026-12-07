using BLL.DTOs.Classes;
using Entity;

namespace BLL;

/// <summary>Validates own selected offer requests and maps only safe offer responses.</summary>
public sealed partial class ClassScheduleService
{
    /// <summary>Returns the caller's live offer without requiring payment coverage.</summary>
    public async Task<(ClassWaitlistOfferStatus Status, ClassWaitlistOfferResponse? Offer)> ReadWaitlistOfferAsync(
        int gymId, string actorId, Guid membershipRevision, Guid classId, CancellationToken cancellationToken)
    {
        var validation = ValidateOfferScope(gymId, actorId, membershipRevision, classId);
        if (validation != ClassWaitlistOfferStatus.Saved) return (validation, null);
        var (status, offer) = await repository.ReadWaitlistOfferAsync(gymId, actorId, membershipRevision, classId, cancellationToken);
        return (status, offer is null ? null : mapper.Map<ClassWaitlistOfferResponse>(offer));
    }

    /// <summary>Requests conversion of the exact own hold after locked authority, coverage and deadline checks.</summary>
    public Task<ClassWaitlistOfferStatus> ConfirmWaitlistOfferAsync(int gymId, string actorId, Guid membershipRevision,
        Guid classId, Guid offerId, CancellationToken cancellationToken) =>
        WriteOfferAsync(gymId, actorId, membershipRevision, classId, offerId, false, cancellationToken);

    /// <summary>Declines only the exact own offer without requiring payment coverage.</summary>
    public Task<ClassWaitlistOfferStatus> DeclineWaitlistOfferAsync(int gymId, string actorId, Guid membershipRevision,
        Guid classId, Guid offerId, CancellationToken cancellationToken) =>
        WriteOfferAsync(gymId, actorId, membershipRevision, classId, offerId, true, cancellationToken);

    /// <summary>Rejects invalid identifiers before delegating the exact offer action to locked persistence.</summary>
    private Task<ClassWaitlistOfferStatus> WriteOfferAsync(int gymId, string actorId, Guid membershipRevision,
        Guid classId, Guid offerId, bool decline, CancellationToken cancellationToken)
    {
        var validation = ValidateOfferScope(gymId, actorId, membershipRevision, classId);
        if (validation != ClassWaitlistOfferStatus.Saved) return Task.FromResult(validation);
        return offerId == Guid.Empty ? Task.FromResult(ClassWaitlistOfferStatus.Invalid) :
            repository.WriteWaitlistOfferAsync(gymId, actorId, membershipRevision, classId, offerId, decline,
                PaymentCoveragePolicy.BusinessDate, cancellationToken);
    }

    /// <summary>Checks trusted Student scope and the occurrence identifier independently of MVC.</summary>
    private static ClassWaitlistOfferStatus ValidateOfferScope(int gymId, string actorId, Guid membershipRevision, Guid classId) =>
        !HasDetailScope(gymId, actorId, membershipRevision) ? ClassWaitlistOfferStatus.Forbidden :
        classId == Guid.Empty ? ClassWaitlistOfferStatus.Invalid : ClassWaitlistOfferStatus.Saved;
}
