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

    /// <summary>Authorizes the selected staff member (GymAdmin or Trainer) and lists the routines of a ficha within their gym.</summary>
    public async Task<RoutineListResponse?> ListForTrainerAsync(int gymId, AccountRole role, string trainerId, int studentId,
        CancellationToken cancellationToken, Guid? revision = null)
    {
        RequireStaff(gymId, role, trainerId);
        var routines = await repository.ListForTrainerAsync(gymId, trainerId, studentId, cancellationToken, revision);
        return routines is null ? null : MapList(routines);
    }

    /// <summary>Authorizes the selected staff member and reads one routine of a ficha within their gym.</summary>
    public async Task<RoutineResponse?> ReadForTrainerAsync(int gymId, AccountRole role, string trainerId, int studentId, int routineId,
        CancellationToken cancellationToken, Guid? revision = null)
    {
        RequireStaff(gymId, role, trainerId);
        var routine = await repository.FindForTrainerAsync(gymId, trainerId, studentId, routineId, cancellationToken, revision);
        return routine is null ? null : mapper.Map<RoutineResponse>(routine);
    }

    /// <summary>Authorizes the student and lists only the routines of their linked record; null when no record is linked.</summary>
    public async Task<RoutineListResponse?> ListForStudentAsync(int gymId, AccountRole role, string accountId, CancellationToken cancellationToken)
    {
        RequireRole(gymId, role, AccountRole.Student);
        if (string.IsNullOrWhiteSpace(accountId)) throw new UnauthorizedAccessException();
        var routines = await repository.ListForStudentAsync(gymId, accountId, cancellationToken);
        return routines is null ? null : MapList(routines);
    }

    /// <summary>Reads one routine of the student's linked record; rejects accounts without a record and returns null for foreign routines.</summary>
    public async Task<RoutineResponse?> ReadForStudentAsync(int gymId, AccountRole role, string accountId, int routineId,
        CancellationToken cancellationToken)
    {
        RequireRole(gymId, role, AccountRole.Student);
        if (string.IsNullOrWhiteSpace(accountId)) throw new UnauthorizedAccessException();
        var result = await repository.FindForStudentAsync(gymId, accountId, routineId, cancellationToken) ?? throw new UnauthorizedAccessException();
        return result.Routine is null ? null : mapper.Map<RoutineResponse>(result.Routine);
    }

    /// <summary>Validates a new named routine and creates it for the ficha.</summary>
    public Task<RoutineResponse?> CreateAsync(int gymId, AccountRole role, string trainerId, int studentId,
        PublishRoutineRequest request, CancellationToken cancellationToken, Guid? membershipRevision = null)
    {
        RequireStaff(gymId, role, trainerId);
        var publication = RoutinePublicationBuilder.Build(studentId, 0, request);
        return PublishAsync(gymId, trainerId, publication, null, cancellationToken, membershipRevision);
    }

    /// <summary>Validates the entire routine before replacing it with the expected revision.</summary>
    public Task<RoutineResponse?> ReplaceAsync(int gymId, AccountRole role, string trainerId, int studentId, int routineId,
        PublishRoutineRequest request, CancellationToken cancellationToken, Guid? membershipRevision = null)
    {
        RequireStaff(gymId, role, trainerId);
        if (routineId <= 0) return Task.FromResult<RoutineResponse?>(null);
        var publication = RoutinePublicationBuilder.Build(studentId, routineId, request);
        if (request.ExpectedRevision is not Guid expected || expected == Guid.Empty)
            throw new ArgumentException("The expected revision is required to replace a routine.", nameof(request));
        return PublishAsync(gymId, trainerId, publication, expected, cancellationToken, membershipRevision);
    }

    /// <summary>Deletes one routine of a ficha in the staff member's scope; false when it does not exist.</summary>
    public async Task<bool> DeleteAsync(int gymId, AccountRole role, string trainerId, int studentId, int routineId,
        CancellationToken cancellationToken, Guid? membershipRevision = null)
    {
        RequireStaff(gymId, role, trainerId);
        return await repository.DeleteAsync(gymId, trainerId, studentId, routineId, cancellationToken, membershipRevision) switch
        {
            var item when item == RoutineWriteOutcome.Deleted => true,
            var item when item == RoutineWriteOutcome.NotFound => false,
            var item when item == RoutineWriteOutcome.Forbidden => throw new UnauthorizedAccessException(),
            _ => throw new InvalidOperationException("Unknown routine deletion outcome.")
        };
    }

    /// <summary>Requests publication and maps the persisted outcome.</summary>
    private async Task<RoutineResponse?> PublishAsync(int gymId, string trainerId, StudentRoutine publication, Guid? expectedRevision,
        CancellationToken cancellationToken, Guid? membershipRevision)
    {
        var result = await repository.PublishAsync(gymId, trainerId, publication, expectedRevision, cancellationToken, membershipRevision);
        return result.Outcome switch
        {
            var item when item == RoutineWriteOutcome.Published => mapper.Map<RoutineResponse>(result.Routine),
            var item when item == RoutineWriteOutcome.NotFound => null,
            var item when item == RoutineWriteOutcome.Forbidden => throw new UnauthorizedAccessException(),
            var item when item == RoutineWriteOutcome.RevisionConflict => throw new RoutineRevisionConflictException(),
            var item when item == RoutineWriteOutcome.DuplicateName => throw new RoutineNameConflictException(),
            _ => throw new InvalidOperationException("Unknown routine publication outcome.")
        };
    }

    /// <summary>Maps persisted routines to selector summaries.</summary>
    private RoutineListResponse MapList(IEnumerable<StudentRoutine> routines) =>
        new RoutineListResponse(routines.Select(mapper.Map<RoutineSummaryResponse>).ToArray());

    /// <summary>Checks the required role and the session gym scope.</summary>
    private static void RequireRole(int gymId, AccountRole role, AccountRole requiredRole)
    {
        if (gymId <= 0 || role != requiredRole) throw new UnauthorizedAccessException();
    }

    /// <summary>Checks that the selected tenant role is routine staff (GymAdmin or Trainer) within a gym scope with an actor.</summary>
    private static void RequireStaff(int gymId, AccountRole role, string trainerId)
    {
        if (gymId <= 0 || !(role == AccountRole.GymAdmin || role == AccountRole.Trainer) || string.IsNullOrWhiteSpace(trainerId))
            throw new UnauthorizedAccessException();
    }
}
