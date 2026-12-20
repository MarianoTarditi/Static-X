using BLL.DTOs.Students;
using Entity;

namespace BLL.Services.Interfaces;

public interface IStudentService
{
    Task<StudentEmailLookupResponse?> FindByEmailAsync(int gymId, AccountRole role, string? email, CancellationToken cancellationToken = default,
        string? trainerId = null, Guid? revision = null) => throw new NotSupportedException();
    Task<bool?> ReadStudentDniAsync(int gymId, string actorId, Guid revision, int studentId, CancellationToken cancellationToken) => throw new UnauthorizedAccessException();
    Task<bool?> SetStudentDniAsync(int gymId, string actorId, Guid revision, int studentId, StudentDniRequest request,
        CancellationToken cancellationToken) => throw new UnauthorizedAccessException();
    Task<IReadOnlyList<StudentResponse>?> ExportSelectedAsync(int gymId, string actorId, Guid revision, ExportStudentsRequest request, CancellationToken ct);
    Task<StudentTrainerResponse?> ReadTrainerAssignmentAsync(int gymId, string actorId, Guid revision, int studentId, CancellationToken ct);
    Task<bool> AssignTrainerAsync(int gymId, string actorId, Guid revision, int studentId, AssignTrainerRequest request, CancellationToken ct);
    Task<bool> ClearTrainerAssignmentAsync(int gymId, string actorId, Guid revision, int studentId, CancellationToken ct);

    Task<StudentRetentionReportResponse> ReadRetentionAsync(int gymId, string actorId, Guid revision,
        StudentMovementReportRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

    Task<StudentMovementReportResponse> ReadMovementsAsync(int gymId, string actorId, Guid revision,
        StudentMovementReportRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

    Task<StudentMovementDetailPageResponse> ReadMovementDetailsAsync(int gymId, string actorId, Guid revision,
        StudentMovementDetailRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

    Task<StudentResponse> AddAsync(int gymId, CreateStudentRequest request,
        CancellationToken cancellationToken = default);
    Task<StudentResponse?> FindAsync(int gymId, int studentId, CancellationToken cancellationToken = default, string? trainerId = null, Guid? revision = null);
    Task<StudentProfileResponse?> FindProfileAsync(int gymId, AccountRole role, int studentId, CancellationToken cancellationToken = default, string? trainerId = null, Guid? revision = null);
    Task<StudentResponse?> UpdateAsync(int gymId, int studentId, UpdateStudentRequest request,
        CancellationToken cancellationToken = default);
    Task<StudentResponse?> DeactivateAsync(int gymId, int studentId, CancellationToken cancellationToken = default);
    Task<bool?> DeleteUnlinkedAsync(int gymId, int studentId, CancellationToken cancellationToken = default);
    Task<StudentResponse?> ReactivateAsync(int gymId, int studentId, CancellationToken cancellationToken = default);
    Task<StudentResponse?> UnenrollAsync(int gymId, int studentId, CancellationToken cancellationToken = default);
    Task<StudentRosterResponse> ListRosterAsync(int gymId, AccountRole role, StudentRosterRequest request, CancellationToken cancellationToken = default, string? trainerId = null, Guid? revision = null);
    Task<StudentListResponse> ListAsync(int gymId, StudentListRequest request, CancellationToken cancellationToken = default, string? trainerId = null, Guid? revision = null);
}
