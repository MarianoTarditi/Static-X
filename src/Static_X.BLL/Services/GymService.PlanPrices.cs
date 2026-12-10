using BLL.DTOs.Gyms;
using BLL.DTOs.Payments;
using Entity;

namespace BLL;

/// <summary>Validates effective pricing for the selected plan.</summary>
public sealed partial class GymService
{
    /// <summary>Reads the plan's immutable prices in effective date order.</summary>
    public async Task<IReadOnlyList<PassPriceResponse>?> ListPlanPricesAsync(int gymId, string actorId, Guid revision, long planId, DateOnly? after, CancellationToken ct)
    {
        ValidateProfileScope(gymId, actorId, revision);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(planId);
        var rows = await repository.ReadPlanPricesAsync(gymId, actorId, revision, planId, after, ct);
        return rows is null ? null : mapper.Map<PassPriceResponse[]>(rows);
    }

    /// <summary>Validates the amount and prevents backdating new plan prices.</summary>
    public Task<GymPlanChangeStatus> SchedulePlanPriceAsync(int gymId, string actorId, Guid revision, long planId, ScheduleGymPlanPriceRequest request, CancellationToken ct)
    {
        ValidateProfileScope(gymId, actorId, revision);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(planId);
        ArgumentNullException.ThrowIfNull(request);
        var now = clock.GetUtcNow().ToUniversalTime();
        if (request.AmountCents is <= 0 or > 10_000_000_000 || request.EffectiveFrom < PaymentCoveragePolicy.BusinessDate(now))
            throw new ArgumentException("Invalid plan price or effective date.", nameof(request));
        return repository.SchedulePlanPriceAsync(actorId, revision, new GymPassPrice
        {
            GymId = gymId, PlanId = planId, AmountCents = request.AmountCents, EffectiveFrom = request.EffectiveFrom,
            CreatedAt = now, CreatedBy = actorId
        }, ct);
    }
}
