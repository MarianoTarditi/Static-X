using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Stores student payment adjustments under the same gym mutex as confirmation.</summary>
public sealed partial class GymRepository
{
    /// <summary>Updates only the adjustment settings for the live selected administrator.</summary>
    public async Task<Gym> WriteStudentPaymentSettingsAsync(int gymId, string actorId, Guid revision, long enrollmentFeeCents, int cashDiscountBasisPoints, CancellationToken ct)
    {
        await using var tx = await context.Database.BeginTransactionAsync(ct);
        if (await TenantAccountLock.AcquireAsync(context, gymId, ct) != 1 ||
            await SelectedProfile(gymId, actorId, revision).ExecuteUpdateAsync(setters => setters
                .SetProperty(gym => gym.StudentEnrollmentFeeCents, enrollmentFeeCents)
                .SetProperty(gym => gym.StudentCashDiscountBasisPoints, cashDiscountBasisPoints), ct) != 1)
            throw new UnauthorizedAccessException();
        var result = await ReadProfileAsync(gymId, actorId, revision, ct);
        await tx.CommitAsync(ct);
        return result;
    }
}
