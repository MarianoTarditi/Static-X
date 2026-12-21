using DAL.Repositories.Models;

namespace BLL;

/// <summary>Validates platform authority before logically deleting a suspended gym.</summary>
public sealed partial class GymService
{
    /// <summary>Deletes a suspended gym logically, returning false when it is unknown and refusing gyms that are not suspended.</summary>
    public async Task<bool> DeleteAsync(int gymId, string actorId, bool isPlatformAdministrator, CancellationToken cancellationToken = default)
    {
        ValidateOperator(gymId, actorId, isPlatformAdministrator);
        return await repository.DeleteAsync(gymId, actorId, clock.GetUtcNow(), cancellationToken) switch
        {
            var item when item == GymDeletionOutcome.Deleted => true,
            var item when item == GymDeletionOutcome.NotSuspended => throw new InvalidOperationException("Only suspended gyms can be deleted."),
            _ => false,
        };
    }
}
