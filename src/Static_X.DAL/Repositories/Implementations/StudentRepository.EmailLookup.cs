using DAL.Repositories.Models;
using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Reads a single roster row by exact normalized email.</summary>
public sealed partial class StudentRepository
{
    /// <summary>Returns the same-gym roster row whose stored normalized email equals the given value, within the staff scope.</summary>
    public Task<StudentRosterRow?> FindRosterRowByEmailAsync(int gymId, string normalizedEmail, DateTime utcNow, DateOnly businessDate,
        DateOnly expiringBefore, CancellationToken cancellationToken, TrainerStudentScope? trainer = null)
    {
        var criteria = new StudentRosterQuery(null, null, null, null, utcNow, businessDate, expiringBefore, 0, 1);
        return StudentRosterQueries.Filtered(context, gymId, criteria, trainer).TagWith("StudentEmailLookup")
            .Where(row => row.Email == normalizedEmail).OrderBy(row => row.Id).FirstOrDefaultAsync(cancellationToken);
    }
}
