using Entity;

namespace DAL.Repositories.Interfaces;

public interface IWaitlistWhatsAppRepository
{
    Task<WaitlistWhatsAppConsent?> ReadAsync(int gymId, string actorId, Guid revision, CancellationToken cancellationToken);
    Task<WaitlistWhatsAppConsent> StartAsync(int gymId, string actorId, Guid revision, string senderDigest,
        string challengeDigest, TimeSpan lifetime, CancellationToken cancellationToken);
    Task RevokeAsync(int gymId, string actorId, Guid revision, CancellationToken cancellationToken);
    Task<bool> VerifyAsync(int recipientGymId, string authenticatedSenderDigest, string challengeDigest, CancellationToken cancellationToken);
}
