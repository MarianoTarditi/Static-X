using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Reads the selected roster rows with live administrator authority.</summary>
public sealed partial class StudentRepository
{
    /// <summary>Uses the same query to check the selected gym and read its matching fichas.</summary>
    public async Task<IReadOnlyList<Student>> ReadSelectedForExportAsync(int gymId, string actorId, Guid revision, int[] studentIds, CancellationToken ct)
    {
        var rows = await (from gym in AssignmentAdminGym(gymId, actorId, revision)
                          join student in context.Alumnos.Where(row => studentIds.Contains(row.Id) && row.DeletedAt == null)
                              on gym.Id equals student.GymId into selected
                          from student in selected.DefaultIfEmpty()
                          orderby student.Id
                          select new { Student = student }).AsNoTracking().ToArrayAsync(ct);
        if (rows.Length == 0) throw new UnauthorizedAccessException();
        return rows.Where(row => row.Student is not null).Select(row => row.Student).ToArray();
    }
}
