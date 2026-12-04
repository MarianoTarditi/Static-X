using BLL.DTOs.Students;
using Entity;

namespace BLL.Services.Interfaces;

public interface IStudentService
{
    Task<StudentResponse> AddAsync(int gymId, CreateStudentRequest request,
        CancellationToken cancellationToken = default);
    Task<StudentResponse?> FindAsync(int gymId, int studentId, CancellationToken cancellationToken = default);
    Task<StudentProfileResponse?> FindProfileAsync(int gymId, AccountRole role, int studentId, CancellationToken cancellationToken = default);
    Task<StudentResponse?> UpdateAsync(int gymId, int studentId, UpdateStudentRequest request,
        CancellationToken cancellationToken = default);
    Task<StudentResponse?> DeactivateAsync(int gymId, int studentId, CancellationToken cancellationToken = default);
    Task<StudentResponse?> ReactivateAsync(int gymId, int studentId, CancellationToken cancellationToken = default);
    Task<StudentRosterResponse> ListRosterAsync(int gymId, AccountRole role, StudentRosterRequest request, CancellationToken cancellationToken = default);
    Task<StudentListResponse> ListAsync(int gymId, StudentListRequest request, CancellationToken cancellationToken = default);
}
