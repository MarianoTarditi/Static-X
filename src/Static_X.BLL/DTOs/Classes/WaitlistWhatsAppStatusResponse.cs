namespace BLL.DTOs.Classes;

/// <summary>Reports only the caller's current per-gym authorization state.</summary>
public sealed class WaitlistWhatsAppStatusResponse
{
    public WaitlistWhatsAppStatusResponse(bool isVerified, bool isPending) { IsVerified = isVerified; IsPending = isPending; }
    public bool IsVerified { get; }
    public bool IsPending { get; }
}
