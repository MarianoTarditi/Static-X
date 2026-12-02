using BLL.DTOs.Students;

namespace BLL.Services.Interfaces;

public interface IStudentService
{
    Task<StudentResponse> AddAsync(int gymId, CreateStudentRequest request,
        CancellationToken cancellationToken = default);
    Task<StudentResponse?> FindAsync(int gymId, int studentId, CancellationToken cancellationToken = default);
    Task<StudentResponse?> UpdateAsync(int gymId, int studentId, UpdateStudentRequest request,
        CancellationToken cancellationToken = default);
    Task<StudentResponse?> DeactivateAsync(int gymId, int studentId, CancellationToken cancellationToken = default);
    Task<StudentResponse?> ReactivateAsync(int gymId, int studentId, CancellationToken cancellationToken = default);
    Task<StudentListResponse> ListAsync(int gymId, StudentListRequest request, CancellationToken cancellationToken = default);
}
