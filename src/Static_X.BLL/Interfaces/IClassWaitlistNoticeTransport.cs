namespace BLL.Services.Interfaces;

/// <summary>Defines contact-free simulation only; no production adapter is registered.</summary>
public interface IClassWaitlistNoticeTransport
{
    Task SimulateAsync(int gymId, Guid offerId, CancellationToken cancellationToken);
}
