using BLL.DTOs.Students;
using BLL.Exceptions;
using DAL.Repositories.Models;
using Entity;

namespace BLL;

/// <summary>Coordinates student progress for the current Buenos Aires business date.</summary>
public sealed partial class RoutineService
{
    private static readonly TimeZoneInfo ProgressZone = TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");

    /// <summary>Loads the marks for the requested revision on the current date.</summary>
    public async Task<RoutineProgressResponse?> ReadProgressAsync(int gymId, AccountRole role, string accountId, Guid membershipRevision,
        int routineId, Guid routineRevision, CancellationToken cancellationToken)
    {
        ValidateProgressScope(gymId, role, accountId, membershipRevision);
        var date = ProgressDate();
        var marks = await repository.ReadProgressAsync(gymId, accountId, membershipRevision, routineId, routineRevision, date, cancellationToken);
        return marks is null ? null : new RoutineProgressResponse(date,
            marks.GroupBy(c => c.DayPosition).ToDictionary(day => day.Key, day => day.Select(c => c.ExercisePosition).ToArray()));
    }

    /// <summary>Rejects stale dates and sets one mark without replaying a toggle.</summary>
    public async Task<bool> SetCompletionAsync(int gymId, AccountRole role, string accountId, Guid membershipRevision,
        int routineId, Guid routineRevision, int day, int exercise, RoutineCompletionRequest request, CancellationToken cancellationToken)
    {
        ValidateProgressScope(gymId, role, accountId, membershipRevision);
        if (request.Completed is not bool completed || request.BusinessDate is null || day < 0 || exercise < 0 || routineId <= 0 || routineRevision == Guid.Empty)
            throw new ArgumentException("Invalid exercise completion request.", nameof(request));
        var date = ProgressDate();
        if (request.BusinessDate != date) throw new RoutineRevisionConflictException();
        var outcome = await repository.SetCompletionAsync(gymId, accountId, membershipRevision, routineId, routineRevision, date,
            day, exercise, completed, cancellationToken);
        return outcome switch
        {
            var item when item == RoutineProgressWriteOutcome.Saved => true,
            var item when item == RoutineProgressWriteOutcome.ExerciseNotFound => false,
            var item when item == RoutineProgressWriteOutcome.Forbidden => throw new UnauthorizedAccessException(),
            var item when item == RoutineProgressWriteOutcome.StaleRoutine => throw new RoutineRevisionConflictException(),
            _ => throw new InvalidOperationException("Unknown exercise completion outcome.")
        };
    }

    /// <summary>Resolves the calendar date from the server clock.</summary>
    private DateOnly ProgressDate() => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), ProgressZone).DateTime);

    /// <summary>Requires a student identity and exact selected membership revision.</summary>
    private static void ValidateProgressScope(int gymId, AccountRole role, string accountId, Guid revision)
    {
        RequireRole(gymId, role, AccountRole.Student);
        if (string.IsNullOrWhiteSpace(accountId) || revision == Guid.Empty) throw new UnauthorizedAccessException();
    }
}
