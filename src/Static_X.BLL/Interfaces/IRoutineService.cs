using BLL.DTOs.Students;
using Entity;

namespace BLL.Services.Interfaces;

public interface IRoutineService
{
    Task<RoutineListResponse?> ListForTrainerAsync(int gymId, AccountRole role, string trainerId, int studentId, CancellationToken cancellationToken, Guid? revision = null);
    Task<RoutineResponse?> ReadForTrainerAsync(int gymId, AccountRole role, string trainerId, int studentId, int routineId, CancellationToken cancellationToken, Guid? revision = null);
    Task<RoutineListResponse?> ListForStudentAsync(int gymId, AccountRole role, string accountId, CancellationToken cancellationToken);
    Task<RoutineResponse?> ReadForStudentAsync(int gymId, AccountRole role, string accountId, int routineId, CancellationToken cancellationToken);
    Task<RoutineProgressResponse?> ReadProgressAsync(int gymId, AccountRole role, string accountId, Guid membershipRevision,
        int routineId, Guid routineRevision, CancellationToken cancellationToken);
    Task<bool> SetCompletionAsync(int gymId, AccountRole role, string accountId, Guid membershipRevision,
        int routineId, Guid routineRevision, int day, int exercise, RoutineCompletionRequest request, CancellationToken cancellationToken);
    Task<RoutineResponse?> CreateAsync(int gymId, AccountRole role, string trainerId, int studentId,
        PublishRoutineRequest request, CancellationToken cancellationToken, Guid? membershipRevision = null);
    Task<RoutineResponse?> ReplaceAsync(int gymId, AccountRole role, string trainerId, int studentId, int routineId,
        PublishRoutineRequest request, CancellationToken cancellationToken, Guid? membershipRevision = null);
    Task<bool> DeleteAsync(int gymId, AccountRole role, string trainerId, int studentId, int routineId,
        CancellationToken cancellationToken, Guid? membershipRevision = null);
}
