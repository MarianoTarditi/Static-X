using BLL.DTOs.Students;
using Entity;

namespace BLL;

/// <summary>Validates and normalizes routine content for both manual and generated publications.</summary>
internal static class RoutinePublicationBuilder
{
    /// <summary>Builds ordered routine entities from a request using the publication business rules.</summary>
    internal static StudentRoutine Build(int studentId, int routineId, PublishRoutineRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Days is not { Length: >= 1 and <= 31 })
            throw new ArgumentException("Between 1 and 31 days are required.", nameof(request));

        var routine = new StudentRoutine
        {
            StudentId = studentId,
            ReviewOn = request.ReviewOn,
            Id = routineId,
            Name = NormalizeName(request.Name),
            Instructions = NormalizeMetadata(request.Instructions, PublishRoutineRequest.InstructionsMaxLength, "Routine instructions")
        };
        foreach (var day in request.Days)
        {
            if (day?.Exercises is not { Length: >= 1 and <= 50 })
                throw new ArgumentException("Each day must have between 1 and 50 exercises.", nameof(request));

            var targetDay = new StudentRoutineDay
            {
                RoutineId = routineId,
                Position = routine.Days.Count,
                Name = NormalizeMetadata(day.Name, RoutineDayRequest.NameMaxLength, "Day name"),
                Instructions = NormalizeMetadata(day.Instructions, RoutineDayRequest.InstructionsMaxLength, "Day instructions")
            };
            foreach (var exercise in day.Exercises)
            {
                if (exercise is null || string.IsNullOrWhiteSpace(exercise.Name) || exercise.Name.Length > 200 ||
                    exercise.Sets <= 0 ||
                    !((exercise.Repetitions is > 0 && exercise.DurationSeconds is null) ||
                      (exercise.DurationSeconds is > 0 && exercise.Repetitions is null)) ||
                    exercise.RestSeconds < 0 || exercise.Notes?.Length > 2000)
                    throw new ArgumentException("Each exercise requires a valid name, positive sets, exactly one positive target (repetitions or durationSeconds), nonnegative rest, and valid notes.", nameof(request));

                targetDay.Exercises.Add(new StudentRoutineExercise
                {
                    RoutineId = routineId,
                    DayPosition = targetDay.Position,
                    Position = targetDay.Exercises.Count,
                    Name = exercise.Name.Trim(),
                    Sets = exercise.Sets,
                    Repetitions = exercise.Repetitions,
                    DurationSeconds = exercise.DurationSeconds,
                    RestSeconds = exercise.RestSeconds,
                    Notes = exercise.Notes
                });
            }
            routine.Days.Add(targetDay);
        }
        return routine;
    }

    /// <summary>Requires a trimmed, non-empty routine name within the allowed length.</summary>
    private static string NormalizeName(string? value)
    {
        var name = value?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > PublishRoutineRequest.NameMaxLength)
            throw new ArgumentException($"The routine name is required and must be at most {PublishRoutineRequest.NameMaxLength} characters.", "request");
        return name;
    }

    /// <summary>Checks optional metadata length before normalizing empty values.</summary>
    private static string? NormalizeMetadata(string? value, int maxLength, string field)
    {
        if (value?.Length > maxLength)
            throw new ArgumentException($"{field} must be at most {maxLength} characters.");
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
