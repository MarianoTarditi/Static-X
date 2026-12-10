using BLL.DTOs.Classes;
using BLL.Services.Interfaces;
using DAL.Repositories.Interfaces;
using Entity;

namespace BLL;

/// <summary>Validates independent delivery evidence without changing dispatch eligibility or business offers.</summary>
public sealed class ClassWaitlistDispatchStatusService : IClassWaitlistDispatchStatusService
{
    private readonly IClassScheduleRepository repository;

    /// <summary>Receives the existing class persistence owner without adding runtime registration.</summary>
    public ClassWaitlistDispatchStatusService(IClassScheduleRepository repository)
    {
        this.repository = repository;
    }

    /// <summary>Accepts only exact bounded identifiers and supported delivery facts for a trusted tenant.</summary>
    public Task<bool> RecordAsync(int trustedGymId, ClassWaitlistDispatchStatusRequest request, CancellationToken cancellationToken)
    {
        if (trustedGymId <= 0 || request.AttemptId == Guid.Empty || !ProviderId(request.WabaId) || !ProviderId(request.PhoneNumberId) ||
            request.MessageId is not { Length: > 0 and <= 512 } || request.MessageId.Any(c => c < '!' || c > '~'))
            return Task.FromResult(false);
        var evidence = request.Status switch
        {
            "sent" => ClassWaitlistDispatchEvidence.Sent,
            "delivered" => ClassWaitlistDispatchEvidence.Sent | ClassWaitlistDispatchEvidence.Delivered,
            "read" => ClassWaitlistDispatchEvidence.Sent | ClassWaitlistDispatchEvidence.Delivered | ClassWaitlistDispatchEvidence.Read,
            "failed" => ClassWaitlistDispatchEvidence.Failed,
            _ => ClassWaitlistDispatchEvidence.None
        };
        return evidence == ClassWaitlistDispatchEvidence.None ? Task.FromResult(false) :
            repository.RecordWaitlistDispatchStatusAsync(trustedGymId, request.AttemptId,
                new ClassWaitlistDispatchIdentity(request.WabaId, request.PhoneNumberId), request.MessageId, evidence, cancellationToken);
    }

    /// <summary>Rejects malformed provider identities independently of HTTP parsing.</summary>
    private static bool ProviderId(string value) => value is { Length: > 0 and <= 32 } && value.All(c => c is >= '0' and <= '9');
}
