using BLL.DTOs.Payments;
using BLL.Services.Interfaces;
using Entity;

namespace BLL;

/// <summary>Sends each claimed reminder at most once through the real transport and records provider evidence without resending.</summary>
public sealed partial class PaymentService
{
    /// <summary>Claims and commits each attempt before one provider request; only a provably unsent provider-unavailable outcome is released.</summary>
    private async Task DispatchReminderAttemptsAsync(int gymId, IFeeReminderDeliveryTransport transport, CancellationToken cancellationToken)
    {
        if (transport.SendingIdentityFor(gymId) is not { } identity) return;
        for (var processed = 0; processed < 100; processed++)
        {
            var (found, claim) = await repository.ClaimReminderDispatchAsync(gymId, time,
                now => (PaymentCoveragePolicy.BusinessDate(now), PaymentCoveragePolicy.BusinessTime(now)),
                ReminderStageTime, CanUseReminderRecipient, identity.WabaId, identity.PhoneNumberId, cancellationToken);
            if (!found) break;
            if (claim is null) continue;

            // The claim is committed and the gym mutex released; decryption and the provider request happen outside the lock.
            if (ReadReminderRecipient(claim.Consent) is not { } recipient)
            {
                if (!await repository.AbandonReminderDispatchAsync(gymId, claim.SimulationId, claim.DeliveryReference, time.GetUtcNow(),
                        CancellationToken.None))
                    throw new InvalidOperationException("The unsent reminder attempt could not be closed.");
                continue;
            }

            var (outcome, messageId) = await SendReminderOnceAsync(transport, gymId, recipient, claim.DeliveryReference, cancellationToken);
            if (outcome == FeeReminderDeliveryOutcome.ProviderUnavailable)
            {
                // Meta accepted nothing, so returning the attempt to Pending is not a resend; the gym's batch stops for this sweep.
                if (await repository.ReleaseReminderDispatchAsync(gymId, claim.SimulationId, claim.DeliveryReference, CancellationToken.None))
                    return;
                // Contradicting provider evidence exists, so the attempt can no longer be proven unsent and is closed as ambiguous.
                outcome = FeeReminderDeliveryOutcome.Ambiguous;
                messageId = null;
                if (!await repository.CompleteReminderDispatchAsync(gymId, claim.SimulationId, claim.DeliveryReference, outcome, messageId,
                        time.GetUtcNow(), CancellationToken.None))
                    throw new InvalidOperationException("The reminder dispatch outcome could not be recorded.");
                return;
            }
            // A provider observation is recorded even if shutdown is requested after the request returned.
            if (!await repository.CompleteReminderDispatchAsync(gymId, claim.SimulationId, claim.DeliveryReference, outcome, messageId,
                    time.GetUtcNow(), CancellationToken.None))
                throw new InvalidOperationException("The reminder dispatch outcome could not be recorded.");
        }
    }

    /// <summary>Invokes the transport exactly once; caller cancellation propagates and leaves the committed attempt uncertain.</summary>
    private static async Task<(FeeReminderDeliveryOutcome Outcome, string? MessageId)> SendReminderOnceAsync(
        IFeeReminderDeliveryTransport transport, int gymId, string recipient, Guid deliveryReference, CancellationToken cancellationToken)
    {
        try
        {
            var (outcome, messageId) = await transport.SendAsync(gymId, recipient, deliveryReference, cancellationToken);
            return outcome switch
            {
                FeeReminderDeliveryOutcome.Accepted when ProviderMessageId(messageId) => (FeeReminderDeliveryOutcome.Accepted, messageId),
                FeeReminderDeliveryOutcome.Rejected => (FeeReminderDeliveryOutcome.Rejected, null),
                FeeReminderDeliveryOutcome.ProviderUnavailable when messageId is null => (FeeReminderDeliveryOutcome.ProviderUnavailable, null),
                _ => (FeeReminderDeliveryOutcome.Ambiguous, null)
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception)
        {
            // The request may have reached the provider; an unexpected failure is never treated as rejection.
            return (FeeReminderDeliveryOutcome.Ambiguous, null);
        }
    }

    /// <summary>Accepts only exact bounded identifiers and supported status facts for an authenticated configured tenant.</summary>
    public Task<bool> RecordReminderDeliveryStatusAsync(int trustedGymId, FeeReminderDeliveryStatusRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (trustedGymId <= 0 || request.DeliveryReference == Guid.Empty || !ProviderIdentifier(request.WabaId) ||
            !ProviderIdentifier(request.PhoneNumberId) || !ProviderMessageId(request.MessageId))
            return Task.FromResult(false);
        var evidence = request.Status switch
        {
            "sent" => FeeReminderDeliveryEvidence.Sent,
            "delivered" => FeeReminderDeliveryEvidence.Sent | FeeReminderDeliveryEvidence.Delivered,
            "read" => FeeReminderDeliveryEvidence.Sent | FeeReminderDeliveryEvidence.Delivered | FeeReminderDeliveryEvidence.Read,
            "failed" => FeeReminderDeliveryEvidence.Failed,
            _ => FeeReminderDeliveryEvidence.None
        };
        return evidence == FeeReminderDeliveryEvidence.None ? Task.FromResult(false) :
            repository.RecordReminderDeliveryStatusAsync(trustedGymId, request.DeliveryReference, request.WabaId, request.PhoneNumberId,
                request.MessageId, evidence, cancellationToken);
    }

    /// <summary>Rejects malformed provider identities independently of HTTP parsing.</summary>
    private static bool ProviderIdentifier(string? value) => value is { Length: > 0 and <= 32 } && value.All(c => c is >= '0' and <= '9');

    /// <summary>Accepts only bounded printable ASCII provider message identifiers.</summary>
    private static bool ProviderMessageId(string? value) => value is { Length: > 0 and <= 512 } && value.All(c => c is >= '!' and <= '~');
}
