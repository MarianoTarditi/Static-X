namespace BLL.Services.Interfaces;

/// <summary>Resolves only externally supplied bindings; this slice supplies implementations in tests only.</summary>
public interface IClassWaitlistDispatchRecipientResolver
{
    Task<string?> ResolveAsync(int gymId, Guid offerId, string senderDigest, CancellationToken cancellationToken);
}
