using DAL.Repositories.Models;
using Entity;

namespace DAL.Repositories.Interfaces;

public interface IRoutineRepository
{
    /// <summary>Lists the routines of a same-gym ficha for live routine staff; null when the ficha is outside the actor's scope. `trainerId` holds the acting GymAdmin or Trainer person ID.</summary>
    Task<StudentRoutine[]?> ListForTrainerAsync(int gymId, string trainerId, int studentId, CancellationToken cancellationToken, Guid? revision = null);
    /// <summary>Finds one routine of a same-gym ficha for live routine staff; null when the ficha or routine is outside the actor's scope.</summary>
    Task<StudentRoutine?> FindForTrainerAsync(int gymId, string trainerId, int studentId, int routineId, CancellationToken cancellationToken, Guid? revision = null);
    /// <summary>Lists the routines of the active ficha linked to the student account; null when no ficha is linked.</summary>
    Task<StudentRoutine[]?> ListForStudentAsync(int gymId, string accountId, CancellationToken cancellationToken);
    /// <summary>Finds one routine of the linked ficha; null when no ficha is linked, an empty result when the routine is not theirs.</summary>
    Task<RoutineReadResult?> FindForStudentAsync(int gymId, string accountId, int routineId, CancellationToken cancellationToken);
    Task<StudentExerciseCompletion[]?> ReadProgressAsync(int gymId, string accountId, Guid membershipRevision,
        int routineId, Guid routineRevision, DateOnly date, CancellationToken cancellationToken);
    Task<RoutineProgressWriteOutcome> SetCompletionAsync(int gymId, string accountId, Guid membershipRevision,
        int routineId, Guid routineRevision, DateOnly date, int day, int exercise, bool completed, CancellationToken cancellationToken);
    /// <summary>Creates the routine when its ID is zero, otherwise replaces it when the expected revision is current.</summary>
    Task<RoutineWriteResult> PublishAsync(int gymId, string trainerId, StudentRoutine publication,
        Guid? expectedRevision, CancellationToken cancellationToken, Guid? membershipRevision = null);
    /// <summary>Deletes one routine, its content and its progress marks.</summary>
    Task<RoutineWriteOutcome> DeleteAsync(int gymId, string trainerId, int studentId, int routineId,
        CancellationToken cancellationToken, Guid? membershipRevision = null);
}
