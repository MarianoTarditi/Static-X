using BLL.DTOs.Classes;

namespace BLL.Services.Interfaces;

/// <summary>Provider-independent proof seam; no ingress route or runtime provider is supplied or registered.</summary>
public interface IWaitlistWhatsAppVerifier
{
    Task<bool> VerifyAsync(int trustedRecipientGymId, WaitlistWhatsAppInboundProof proof, CancellationToken cancellationToken);
}
