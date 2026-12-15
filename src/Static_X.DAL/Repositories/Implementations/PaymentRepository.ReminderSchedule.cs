using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Reads and saves the selected gym's reminder calendar.</summary>
public sealed partial class PaymentRepository
{
    /// <summary>Reads saved settings or preview defaults under live administrator authority.</summary>
    public async Task<FeeReminderSchedule> ReadReminderScheduleAsync(int gymId, string actorId, Guid revision, CancellationToken cancellationToken)
    {
        var result = await (from gym in AuthorizedRecentGymQuery(gymId, actorId, revision)
                            join schedule in context.Set<FeeReminderSchedule>().AsNoTracking() on gym equals schedule.GymId into schedules
                            from schedule in schedules.DefaultIfEmpty()
                            select new { Schedule = schedule }).SingleOrDefaultAsync(cancellationToken) ?? throw new UnauthorizedAccessException();
        return result.Schedule ?? new FeeReminderSchedule { GymId = gymId };
    }

    /// <summary>Replaces all stage settings under the same gym lock used for simulation writes.</summary>
    public async Task SaveReminderScheduleAsync(FeeReminderSchedule schedule, string actorId, Guid revision, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        if (await TenantAccountLock.AcquireAsync(context, schedule.GymId, cancellationToken) != 1 ||
            !await AuthorizedRecentGymQuery(schedule.GymId, actorId, revision).AnyAsync(cancellationToken)) throw new UnauthorizedAccessException();
        var existing = await context.Set<FeeReminderSchedule>().SingleOrDefaultAsync(row => row.GymId == schedule.GymId, cancellationToken);
        if (existing is null) context.Add(schedule);
        else context.Entry(existing).CurrentValues.SetValues(schedule);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
