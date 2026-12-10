using BLL.DTOs.Reception;
using Entity;

namespace BLL;

/// <summary>Validates synchronization and review of reported offline occurrences.</summary>
public sealed partial class ReceptionService
{
    /// <summary>Accepts only an identified device report and keeps its client timestamp separate from server receipt.</summary>
    public async Task<ReceptionOfflineRecordResponse?> ReceiveOfflineAsync(int gymId, AccountRole role, string actorId, Guid revision,
        Guid deviceId, Guid eventId, ReceptionOfflineRecordRequest request, CancellationToken cancellationToken)
    {
        ValidateStaff(gymId, role, actorId, revision);
        var now = time.GetUtcNow().ToUniversalTime();
        if (deviceId == Guid.Empty || eventId == Guid.Empty || request is null || request.StudentId <= 0 ||
            request.Kind is not ("Entry" or "Exit") || request.CapturedAt == default || request.CapturedAt - now > TimeSpan.FromMinutes(5))
            throw new ArgumentException("Invalid offline reception report.", nameof(request));

        var row = await repository.ReceiveOfflineAsync(role, revision, new ReceptionOfflineRecord
        {
            GymId = gymId, StudentId = request.StudentId, EventId = eventId, DeviceId = deviceId,
            Kind = request.Kind, CapturedAt = request.CapturedAt.ToUniversalTime(), ReceivedAt = now, ReceivedBy = actorId
        }, cancellationToken);
        return row is null ? null : ToOfflineResponse(row);
    }

    /// <summary>Returns pending reports after the given cursor.</summary>
    public async Task<IReadOnlyList<ReceptionOfflineRecordResponse>> ListPendingOfflineAsync(int gymId, AccountRole role, string actorId,
        Guid revision, long afterId, CancellationToken cancellationToken)
    {
        ValidateStaff(gymId, role, actorId, revision);
        if (afterId < 0) throw new ArgumentOutOfRangeException(nameof(afterId));
        var rows = await repository.ListPendingOfflineAsync(gymId, role, actorId, revision, afterId, cancellationToken);
        return rows.Select(ToOfflineResponse).ToArray();
    }

    /// <summary>Accepts a review disposition without turning a report into an admission or visit.</summary>
    public async Task<ReceptionOfflineRecordResponse?> ReviewOfflineAsync(int gymId, AccountRole role, string actorId, Guid revision,
        long id, ReceptionOfflineReviewRequest request, CancellationToken cancellationToken)
    {
        ValidateStaff(gymId, role, actorId, revision);
        if (id <= 0 || request?.Disposition is not ("Acknowledged" or "Discarded"))
            throw new ArgumentException("Invalid offline reception review.", nameof(request));

        var row = await repository.ReviewOfflineAsync(gymId, role, actorId, revision, id, request.Disposition,
            time.GetUtcNow().ToUniversalTime(), cancellationToken);
        return row is null ? null : ToOfflineResponse(row);
    }

    /// <summary>Maps report metadata without exposing staff identifiers.</summary>
    private static ReceptionOfflineRecordResponse ToOfflineResponse(ReceptionOfflineRecord row) =>
        new(row.Id, row.DeviceId, row.EventId, row.StudentId, row.Kind, row.CapturedAt, row.ReceivedAt, row.Disposition, row.ReviewedAt);
}
