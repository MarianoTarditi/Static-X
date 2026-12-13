using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Persists the selected gym's plan catalog and current student assignments.</summary>
public sealed partial class GymRepository
{
    /// <summary>Reads a bounded catalog page under live selected administrator authority.</summary>
    public async Task<IReadOnlyList<GymPlan>> ReadPlansAsync(int gymId, string actorId, Guid revision, long afterId, bool includeArchived, CancellationToken ct)
    {
        await RequirePlanAdminAsync(gymId, actorId, revision, ct);
        return await context.Set<GymPlan>().AsNoTracking().Where(row => row.GymId == gymId && row.Id > afterId &&
            (includeArchived || row.ArchivedAt == null)).OrderBy(row => row.Id).Take(50).ToArrayAsync(ct);
    }

    /// <summary>Reads a single same-gym plan, including an archived plan.</summary>
    public async Task<GymPlan?> ReadPlanAsync(int gymId, string actorId, Guid revision, long planId, CancellationToken ct)
    {
        await RequirePlanAdminAsync(gymId, actorId, revision, ct);
        return await context.Set<GymPlan>().AsNoTracking().SingleOrDefaultAsync(row => row.GymId == gymId && row.Id == planId, ct);
    }

    /// <summary>Creates a plan or updates the metadata of an active plan under the gym mutex.</summary>
    public async Task<(GymPlanChangeStatus Status, GymPlan? Plan)> SavePlanAsync(int gymId, string actorId, Guid revision, long? planId, GymPlan details, CancellationToken ct)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        await LockPlanAdminAsync(gymId, actorId, revision, ct);
        var plans = context.Set<GymPlan>();
        var plan = planId is null ? new GymPlan { GymId = gymId } : await plans.SingleOrDefaultAsync(row => row.GymId == gymId && row.Id == planId, ct);
        if (plan is null) return (GymPlanChangeStatus.NotFound, null);
        if (plan.ArchivedAt.HasValue) return (GymPlanChangeStatus.Archived, null);

        plan.Name = details.Name;
        plan.Description = details.Description;
        plan.WeeklyBookingLimit = details.WeeklyBookingLimit;
        if (planId is null) plans.Add(plan);
        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return (GymPlanChangeStatus.Applied, plan);
    }

    /// <summary>Archives a plan once and preserves all existing assignments.</summary>
    public async Task<GymPlanChangeStatus> ArchivePlanAsync(int gymId, string actorId, Guid revision, long planId, DateTimeOffset now, CancellationToken ct)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        await LockPlanAdminAsync(gymId, actorId, revision, ct);
        var plan = await context.Set<GymPlan>().SingleOrDefaultAsync(row => row.GymId == gymId && row.Id == planId, ct);
        if (plan is null) return GymPlanChangeStatus.NotFound;
        if (plan.ArchivedAt is null)
        {
            plan.ArchivedAt = now;
            await context.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
        return GymPlanChangeStatus.Applied;
    }

    /// <summary>Distinguishes a missing ficha from an existing ficha with no selected plan.</summary>
    public async Task<(bool StudentExists, GymPlan? Plan)> ReadStudentPlanAsync(int gymId, string actorId, Guid revision, int studentId, CancellationToken ct)
    {
        await RequirePlanAdminAsync(gymId, actorId, revision, ct);
        var selected = await (from student in context.Alumnos
                              where student.GymId == gymId && student.Id == studentId
                              join assignment in context.Set<StudentGymPlan>() on new { student.GymId, StudentId = student.Id }
                                  equals new { assignment.GymId, assignment.StudentId } into assignments
                              from assignment in assignments.DefaultIfEmpty()
                              join plan in context.Set<GymPlan>().AsNoTracking() on new { assignment.GymId, assignment.PlanId }
                                  equals new { plan.GymId, PlanId = plan.Id } into plans
                              from plan in plans.DefaultIfEmpty()
                              select new { Plan = plan }).SingleOrDefaultAsync(ct);
        return (selected is not null, selected?.Plan);
    }

    /// <summary>Replaces or removes a current assignment without allowing new links to archived plans.</summary>
    public async Task<GymPlanChangeStatus> SetStudentPlanAsync(int gymId, string actorId, Guid revision, int studentId, long? planId, CancellationToken ct)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        await LockPlanAdminAsync(gymId, actorId, revision, ct);
        if (!await context.Alumnos.AnyAsync(row => row.GymId == gymId && row.Id == studentId, ct)) return GymPlanChangeStatus.NotFound;

        var assignments = context.Set<StudentGymPlan>();
        var current = await assignments.SingleOrDefaultAsync(row => row.GymId == gymId && row.StudentId == studentId, ct);
        if (current?.PlanId == planId) return GymPlanChangeStatus.Applied;
        if (planId is null)
        {
            if (current is not null) assignments.Remove(current);
        }
        else
        {
            var plan = await context.Set<GymPlan>().AsNoTracking().SingleOrDefaultAsync(row => row.GymId == gymId && row.Id == planId, ct);
            if (plan is null) return GymPlanChangeStatus.NotFound;
            if (plan.ArchivedAt.HasValue) return GymPlanChangeStatus.Archived;
            if (current is null) assignments.Add(new StudentGymPlan { GymId = gymId, StudentId = studentId, PlanId = plan.Id });
            else current.PlanId = plan.Id;
        }
        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return GymPlanChangeStatus.Applied;
    }

    /// <summary>Validates the selected administrator against live membership and gym state.</summary>
    private async Task RequirePlanAdminAsync(int gymId, string actorId, Guid revision, CancellationToken ct)
    {
        if (!await SelectedProfile(gymId, actorId, revision).AnyAsync(ct)) throw new UnauthorizedAccessException();
    }

    /// <summary>Serializes plan changes then rechecks live authority inside the transaction.</summary>
    private async Task LockPlanAdminAsync(int gymId, string actorId, Guid revision, CancellationToken ct)
    {
        if (await TenantAccountLock.AcquireAsync(context, gymId, ct) != 1) throw new UnauthorizedAccessException();
        await RequirePlanAdminAsync(gymId, actorId, revision, ct);
    }
}
