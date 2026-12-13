using AutoMapper;
using BLL.DTOs.Students;
using BLL.Exceptions;
using BLL.Services.Interfaces;
using DAL.Repositories.Interfaces;
using DAL.Repositories.Models;
using Entity;

namespace BLL;

/// <summary>Validates access, prepares publications and returns persisted routines.</summary>
public sealed partial class RoutineService : IRoutineService
{
    private readonly IRoutineRepository repository;
    private readonly IMapper mapper;
    private readonly TimeProvider time;

    /// <summary>Receives the routine repository and response mapper.</summary>
    public RoutineService(IRoutineRepository repository, IMapper mapper, TimeProvider? time = null)
    {
        this.repository = repository;
        this.mapper = mapper;
        this.time = time ?? TimeProvider.System;
    }

    /// <summary>Authorizes the trainer and queries the requested record within their gym.</summary>
    public async Task<RoutineEnvelopeResponse?> ReadForTrainerAsync(int gymId, AccountRole role, string trainerId, int studentId,
        CancellationToken cancellationToken, Guid? revision = null)
    {
        RequireRole(gymId, role, AccountRole.Trainer);
        if (string.IsNullOrWhiteSpace(trainerId)) throw new UnauthorizedAccessException();
        var result = await repository.FindForTrainerAsync(gymId, trainerId, studentId, cancellationToken, revision);
        return result is null ? null : Map(result.Routine);
    }

    /// <summary>Authorizes the student and queries only their linked record.</summary>
    public async Task<RoutineEnvelopeResponse?> ReadForStudentAsync(int gymId, AccountRole role, string accountId,
        CancellationToken cancellationToken)
    {
        RequireRole(gymId, role, AccountRole.Student);
        if (string.IsNullOrWhiteSpace(accountId)) throw new UnauthorizedAccessException();
        var result = await repository.FindForStudentAsync(gymId, accountId, cancellationToken);
        return result is null ? null : Map(result.Routine);
    }

    /// <summary>Validates the entire routine before requesting publication with the expected revision.</summary>
    public async Task<RoutineEnvelopeResponse?> PublishAsync(int gymId, AccountRole role, string trainerId, int studentId,
        PublishRoutineRequest request, CancellationToken cancellationToken, Guid? membershipRevision = null)
    {
        RequireRole(gymId, role, AccountRole.Trainer);
        if (string.IsNullOrWhiteSpace(trainerId)) throw new UnauthorizedAccessException();
        var publication = BuildPublication(studentId, request);
        var result = await repository.PublishAsync(gymId, trainerId, publication, request.ExpectedRevision, cancellationToken, membershipRevision);
        return result.Outcome switch
        {
            RoutineWriteOutcome.Published => Map(result.Routine),
            RoutineWriteOutcome.NotFound => null,
            RoutineWriteOutcome.Forbidden => throw new UnauthorizedAccessException(),
            RoutineWriteOutcome.RevisionConflict => throw new RoutineRevisionConflictException(),
            RoutineWriteOutcome.VideoUnavailable => throw new RoutineVideoUnavailableException(),
            _ => throw new InvalidOperationException("Unknown routine publication outcome.")
        };
    }

    /// <summary>Checks the required role and the session gym scope.</summary>
    private static void RequireRole(int gymId, AccountRole role, AccountRole requiredRole)
    {
        if (gymId <= 0 || role != requiredRole) throw new UnauthorizedAccessException();
    }

    /// <summary>Validates all content and assigns positions according to input order.</summary>
    private static StudentRoutine BuildPublication(int studentId, PublishRoutineRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Days is not { Length: >= 1 and <= 31 })
            throw new ArgumentException("Between 1 and 31 days are required.", nameof(request));

        var routine = new StudentRoutine
        {
            StudentId = studentId,
            ReviewOn = request.ReviewOn,
            Title = NormalizeMetadata(request.Title, PublishRoutineRequest.TitleMaxLength, "Routine title"),
            Instructions = NormalizeMetadata(request.Instructions, PublishRoutineRequest.InstructionsMaxLength, "Routine instructions")
        };
        foreach (var day in request.Days)
        {
            if (day?.Exercises is not { Length: >= 1 and <= 50 })
                throw new ArgumentException("Each day must have between 1 and 50 exercises.", nameof(request));

            var targetDay = new StudentRoutineDay
            {
                StudentId = studentId,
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
                    StudentId = studentId,
                    DayPosition = targetDay.Position,
                    Position = targetDay.Exercises.Count,
                    Name = exercise.Name.Trim(),
                    Sets = exercise.Sets,
                    Repetitions = exercise.Repetitions,
                    DurationSeconds = exercise.DurationSeconds,
                    RestSeconds = exercise.RestSeconds,
                    Notes = exercise.Notes,
                    VideoId = exercise.VideoId
                });
            }
            routine.Days.Add(targetDay);
        }
        return routine;
    }

    /// <summary>Validates optional text length and normalizes blank values to null.</summary>
    private static string? NormalizeMetadata(string? value, int maxLength, string field)
    {
        if (value?.Length > maxLength)
            throw new ArgumentException($"{field} must be at most {maxLength} characters.");
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    /// <summary>Maps a persisted routine or represents the absence of a publication.</summary>
    private RoutineEnvelopeResponse Map(StudentRoutine? routine) =>
        new RoutineEnvelopeResponse(routine is null ? null : mapper.Map<RoutineResponse>(routine));
}
