using DAL.Repositories.Models;
using Entity;

namespace DAL.Repositories.Interfaces;

public interface IRoutineRepository
{
    Task<RoutineReadResult?> FindForTrainerAsync(int gymId, string trainerId, int studentId, CancellationToken cancellationToken, Guid? revision = null);
    Task<RoutineReadResult?> FindForStudentAsync(int gymId, string accountId, CancellationToken cancellationToken);
    Task<StudentExerciseCompletion[]?> ReadProgressAsync(int gymId, string accountId, Guid membershipRevision,
        Guid routineRevision, DateOnly date, CancellationToken cancellationToken);
    Task<RoutineProgressWriteOutcome> SetCompletionAsync(int gymId, string accountId, Guid membershipRevision,
        Guid routineRevision, DateOnly date, int day, int exercise, bool completed, CancellationToken cancellationToken);
    Task<RoutineWriteResult> PublishAsync(int gymId, string trainerId, StudentRoutine publication,
        Guid? expectedRevision, CancellationToken cancellationToken, Guid? membershipRevision = null, Guid? aiSuggestionId = null);
}
