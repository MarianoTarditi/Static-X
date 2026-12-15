using Entity;
using DAL.Repositories.Models;

namespace DAL.Repositories.Interfaces;

// The gym identifier must come from a trusted caller, never from an unauthenticated request.
public interface IStudentRepository
{
    Task<bool?> ReadStudentDniAsync(int gymId, string actorId, Guid revision, int studentId, CancellationToken cancellationToken) => throw new UnauthorizedAccessException();
    Task<bool?> SetStudentDniAsync(int gymId, string actorId, Guid revision, int studentId, string? lookup, CancellationToken cancellationToken) => throw new UnauthorizedAccessException();
    Task<IReadOnlyList<Student>> ReadSelectedForExportAsync(int gymId, string actorId, Guid revision, int[] studentIds, CancellationToken ct);
    Task<(bool StudentExists, StudentTrainerAssignment? Assignment)> ReadTrainerAssignmentAsync(int gymId, string actorId, Guid revision, int studentId, CancellationToken ct);
    Task<bool> SetTrainerAssignmentAsync(int gymId, string actorId, Guid revision, int studentId, string? trainerAccountId, CancellationToken ct);
    Task<IReadOnlyDictionary<string, int?>> ImportAsync(int gymId, string actorId, Guid revision, IReadOnlyList<Student> candidates, bool confirm, CancellationToken ct);
    Task<(IReadOnlyList<StudentVisitDeclineRow> Items, long TotalCount)> ReadVisitDeclinesAsync(int gymId, string actorId,
        Guid revision, DateOnly today, int minimumBaseline, int minimumDeclinePercent, int skip, int take,
        CancellationToken cancellationToken) => throw new NotSupportedException();

    Task<DateTimeOffset?> ReadMovementCoverageAsync(int gymId, string actorId, Guid revision, CancellationToken cancellationToken) => throw new NotSupportedException();

    Task<(long Opening, long Retained)> CountRetentionAsync(int gymId, string actorId, Guid revision,
        DateOnly opening, DateOnly afterClose, CancellationToken cancellationToken) => throw new NotSupportedException();

    Task<(DateTimeOffset? StartedAt, IReadOnlyList<StudentMovementMonth> Months)> ReadMovementsAsync(int gymId, string actorId,
        Guid revision, DateOnly from, DateOnly to, CancellationToken cancellationToken) => throw new NotSupportedException();

    Task<(IReadOnlyList<StudentMovementDetailRow> Items, long TotalCount)> ReadMovementDetailsAsync(int gymId, string actorId,
        Guid revision, DateOnly from, DateOnly to, int skip, int take, CancellationToken cancellationToken) => throw new NotSupportedException();

    Task<Student> AddAsync(Student student, CancellationToken cancellationToken);
    Task<Student?> FindAsync(int gymId, int studentId, CancellationToken cancellationToken, TrainerStudentScope? trainer = null);
    Task<StudentProfileRow?> FindProfileRowAsync(int gymId, int studentId, DateTime utcNow, DateOnly businessDate,
        DateOnly expiringBefore, CancellationToken cancellationToken, TrainerStudentScope? trainer = null);
    Task<Student?> UpdateAsync(int gymId, int studentId, string firstName, string lastName, string email,
        CancellationToken cancellationToken);
    Task<Student?> SetActiveAsync(int gymId, int studentId, bool active, CancellationToken cancellationToken);
    Task<StudentRosterPage> ListRosterAsync(int gymId, StudentRosterQuery query, CancellationToken cancellationToken, TrainerStudentScope? trainer = null);
    Task<StudentPage> ListAsync(int gymId, bool? active, string? search, int offset, int pageSize, CancellationToken cancellationToken, TrainerStudentScope? trainer = null);
}
