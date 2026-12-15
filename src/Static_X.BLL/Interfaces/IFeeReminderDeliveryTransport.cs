using BLL.DTOs.Payments;
using Entity;

namespace BLL.Services.Interfaces;

/// <summary>Sends one approved reminder template per started attempt, echoing only its opaque reference; it never retries.</summary>
public interface IFeeReminderDeliveryTransport
{
    FeeReminderSendingIdentity? SendingIdentityFor(int gymId);
    Task<(FeeReminderDeliveryOutcome Outcome, string? MessageId)> SendAsync(int gymId, string recipient, Guid deliveryReference,
        CancellationToken cancellationToken);
}
