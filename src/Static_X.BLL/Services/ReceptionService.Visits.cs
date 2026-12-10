using BLL.DTOs.Reception;
using Entity;

namespace BLL;

/// <summary>Validates staff requests to inspect open visits and record departures.</summary>
public sealed partial class ReceptionService
{
    /// <summary>Maps a bounded page for the selected staff membership.</summary>
    public async Task<IReadOnlyList<ReceptionOccupantResponse>> ListOccupantsAsync(int gymId, AccountRole role, string actorId, Guid revision,
        int afterStudentId, CancellationToken cancellationToken)
    {
        ValidateStaff(gymId, role, actorId, revision);
        if (afterStudentId < 0) throw new ArgumentOutOfRangeException(nameof(afterStudentId));
        var occupants = await repository.ListOccupantsAsync(gymId, role, actorId, revision, afterStudentId, 50, cancellationToken);
        return occupants.Select(row => new ReceptionOccupantResponse(row.VisitId, row.StudentId, row.StudentName, row.EnteredAt)).ToArray();
    }

    /// <summary>Closes one identified visit with a server timestamp and the selected staff actor.</summary>
    public Task<bool> RecordExitAsync(int gymId, AccountRole role, string actorId, Guid revision, long visitId, CancellationToken cancellationToken)
    {
        ValidateStaff(gymId, role, actorId, revision);
        if (visitId <= 0) throw new ArgumentOutOfRangeException(nameof(visitId));
        return repository.RecordExitAsync(gymId, role, actorId, revision, visitId, time.GetUtcNow().ToUniversalTime(), cancellationToken);
    }
}
