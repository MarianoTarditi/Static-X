using DAL.Repositories.Interfaces;
using DAL.Repositories.Models;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Queries dashboard counts through gym-scoped student record aggregation.</summary>
public sealed class DashboardRepository : IDashboardRepository
{
    private readonly StaticXDbContext context;

    /// <summary>Receives the context used to aggregate persisted student records.</summary>
    public DashboardRepository(StaticXDbContext context)
    {
        this.context = context;
    }

    /// <summary>Gets total, active, inactive and active-without-account counts in one query and returns zeros when no records exist.</summary>
    public async Task<DashboardStudentCounts> GetStudentCountsAsync(int gymId, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gymId);
        return await context.Alumnos.AsNoTracking()
            .Where(student => student.GymId == gymId && student.DeletedAt == null)
            .GroupBy(student => student.GymId)
            .Select(group => new DashboardStudentCounts(group.Count(), group.Count(student => student.IsActive),
                group.Count(student => !student.IsActive),
                group.Count(student => student.IsActive && student.AccountId == null)))
            .SingleOrDefaultAsync(cancellationToken) ?? new DashboardStudentCounts(0, 0, 0, 0);
    }
}
