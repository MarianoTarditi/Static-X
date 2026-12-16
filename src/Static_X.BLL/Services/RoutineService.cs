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
        var publication = RoutinePublicationBuilder.Build(studentId, request);
        var result = await repository.PublishAsync(gymId, trainerId, publication, request.ExpectedRevision, cancellationToken, membershipRevision, request.AiSuggestionId);
        return result.Outcome switch
        {
            RoutineWriteOutcome.Published => Map(result.Routine),
            RoutineWriteOutcome.NotFound => null,
            RoutineWriteOutcome.Forbidden => throw new UnauthorizedAccessException(),
            RoutineWriteOutcome.RevisionConflict => throw new RoutineRevisionConflictException(),
            RoutineWriteOutcome.VideoUnavailable => throw new RoutineVideoUnavailableException(),
            RoutineWriteOutcome.SuggestionClosed => throw new RoutineAiSuggestionClosedException(),
            _ => throw new InvalidOperationException("Unknown routine publication outcome.")
        };
    }

    /// <summary>Checks the required role and the session gym scope.</summary>
    private static void RequireRole(int gymId, AccountRole role, AccountRole requiredRole)
    {
        if (gymId <= 0 || role != requiredRole) throw new UnauthorizedAccessException();
    }

    /// <summary>Maps a persisted routine or represents the absence of a publication.</summary>
    private RoutineEnvelopeResponse Map(StudentRoutine? routine) =>
        new RoutineEnvelopeResponse(routine is null ? null : mapper.Map<RoutineResponse>(routine));
}
