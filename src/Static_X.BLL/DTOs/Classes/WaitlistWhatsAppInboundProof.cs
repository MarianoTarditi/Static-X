namespace BLL.DTOs.Classes;

/// <summary>Carries synthetic or independently authenticated provider sender evidence, never untrusted HTTP claims.</summary>
public sealed class WaitlistWhatsAppInboundProof
{
    public WaitlistWhatsAppInboundProof(string authenticatedSender, string challenge) { AuthenticatedSender = authenticatedSender; Challenge = challenge; }
    public string AuthenticatedSender { get; }
    public string Challenge { get; }
}
