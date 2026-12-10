using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Lists and appends effective prices under selected gym administrator authority.</summary>
public sealed partial class GymRepository
{
    /// <summary>Reads a page of immutable prices for a same-gym plan.</summary>
    public async Task<IReadOnlyList<GymPassPrice>?> ReadPlanPricesAsync(int gymId, string actorId, Guid revision, long planId, DateOnly? after, CancellationToken ct)
    {
        await RequirePlanAdminAsync(gymId, actorId, revision, ct);
        if (!await context.Set<GymPlan>().AnyAsync(p => p.GymId == gymId && p.Id == planId, ct)) return null;
        return await context.GymPassPrices.AsNoTracking()
            .Where(p => p.GymId == gymId && p.PlanId == planId && (after == null || p.EffectiveFrom > after))
            .OrderBy(p => p.EffectiveFrom).Take(50).ToArrayAsync(ct);
    }

    /// <summary>Appends one effective price per plan and date under the same mutex as payment confirmation.</summary>
    public async Task<GymPlanChangeStatus> SchedulePlanPriceAsync(string actorId, Guid revision, GymPassPrice price, CancellationToken ct)
    {
        await using var tx = await context.Database.BeginTransactionAsync(ct);
        await LockPlanAdminAsync(price.GymId, actorId, revision, ct);
        if (!await context.Set<GymPlan>().AnyAsync(p => p.GymId == price.GymId && p.Id == price.PlanId, ct))
            return GymPlanChangeStatus.NotFound;
        if (await context.GymPassPrices.AnyAsync(p => p.GymId == price.GymId && p.PlanId == price.PlanId && p.EffectiveFrom == price.EffectiveFrom, ct))
            return GymPlanChangeStatus.PriceAlreadyScheduled;
        context.GymPassPrices.Add(price);
        await context.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return GymPlanChangeStatus.Applied;
    }
}
