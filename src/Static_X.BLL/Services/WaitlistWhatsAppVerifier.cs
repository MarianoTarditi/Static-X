using BLL.DTOs.Classes;
using BLL.Services.Interfaces;
using DAL.Repositories.Interfaces;

namespace BLL;

/// <summary>Exposes a provider-independent proof seam without registering runtime ingress or a simulation route.</summary>
public sealed class WaitlistWhatsAppVerifier : IWaitlistWhatsAppVerifier
{
    private readonly IWaitlistWhatsAppRepository repository;

    /// <summary>Receives the scoped entity-based consent repository.</summary>
    public WaitlistWhatsAppVerifier(IWaitlistWhatsAppRepository repository)
    {
        this.repository = repository;
    }

    /// <summary>Verifies independently trusted recipient and sender evidence; callers must authenticate both before invoking.</summary>
    public Task<bool> VerifyAsync(int trustedRecipientGymId, WaitlistWhatsAppInboundProof proof, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(proof);
        if (trustedRecipientGymId <= 0 || !WaitlistWhatsAppService.IsCanonicalPhone(proof.AuthenticatedSender) ||
            proof.Challenge is not { Length: 64 } || !proof.Challenge.All(c => c is >= '0' and <= '9' or >= 'A' and <= 'F'))
            return Task.FromResult(false);
        return repository.VerifyAsync(trustedRecipientGymId, WaitlistWhatsAppService.Digest("sender:" + proof.AuthenticatedSender),
            WaitlistWhatsAppService.Digest("challenge:" + proof.Challenge), cancellationToken);
    }
}
