using Entity;
using DAL.Repositories.Models;

namespace DAL.Repositories.Interfaces;

// The gym identifier must come from a trusted caller, never from an unauthenticated request.
public interface IStudentRepository
{
    Task<Student> AddAsync(Student student, CancellationToken cancellationToken);
    Task<Student?> FindAsync(int gymId, int studentId, CancellationToken cancellationToken);
    Task<StudentRosterRow?> FindRosterRowAsync(int gymId, int studentId, DateTime utcNow, DateOnly businessDate,
        DateOnly expiringBefore, CancellationToken cancellationToken);
    Task<Student?> UpdateAsync(int gymId, int studentId, string firstName, string lastName, string email,
        CancellationToken cancellationToken);
    Task<Student?> SetActiveAsync(int gymId, int studentId, bool active, CancellationToken cancellationToken);
    Task<StudentRosterPage> ListRosterAsync(int gymId, StudentRosterQuery query, CancellationToken cancellationToken);
    Task<StudentPage> ListAsync(int gymId, bool? active, string? search, int offset, int pageSize, CancellationToken cancellationToken);
}
