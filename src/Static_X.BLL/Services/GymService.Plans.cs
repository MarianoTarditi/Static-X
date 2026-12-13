using BLL.DTOs.Gyms;
using Entity;

namespace BLL;

/// <summary>Validates administrator operations on gym plans and their assignments.</summary>
public sealed partial class GymService
{
    /// <summary>Validates the cursor and maps the selected catalog page.</summary>
    public async Task<IReadOnlyList<GymPlanResponse>> ListPlansAsync(int gymId, string actorId, Guid revision, long afterId, bool includeArchived, CancellationToken ct)
    {
        ValidateProfileScope(gymId, actorId, revision);
        ArgumentOutOfRangeException.ThrowIfNegative(afterId);
        return mapper.Map<GymPlanResponse[]>(await repository.ReadPlansAsync(gymId, actorId, revision, afterId, includeArchived, ct));
    }

    /// <summary>Maps one selected gym plan if it exists.</summary>
    public async Task<GymPlanResponse?> ReadPlanAsync(int gymId, string actorId, Guid revision, long planId, CancellationToken ct)
    {
        ValidateProfileScope(gymId, actorId, revision);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(planId);
        var plan = await repository.ReadPlanAsync(gymId, actorId, revision, planId, ct);
        return plan is null ? null : mapper.Map<GymPlanResponse>(plan);
    }

    /// <summary>Normalizes editable details and maps the persisted catalog record.</summary>
    public async Task<(GymPlanChangeStatus Status, GymPlanResponse? Plan)> SavePlanAsync(int gymId, string actorId, Guid revision, long? planId, GymPlanRequest request, CancellationToken ct)
    {
        ValidateProfileScope(gymId, actorId, revision);
        if (planId is <= 0) throw new ArgumentOutOfRangeException(nameof(planId));
        ArgumentNullException.ThrowIfNull(request);
        var name = NormalizeProfileField(request.Name, 100) ?? throw new ArgumentException("A plan name is required.", nameof(request));
        var description = NormalizeProfileField(request.Description, 500);
        if (request.WeeklyBookingLimit is <= 0) throw new ArgumentOutOfRangeException(nameof(request));
        var (status, plan) = await repository.SavePlanAsync(gymId, actorId, revision, planId,
            new GymPlan { Name = name, Description = description, WeeklyBookingLimit = request.WeeklyBookingLimit }, ct);
        return (status, plan is null ? null : mapper.Map<GymPlanResponse>(plan));
    }

    /// <summary>Archives a selected plan with the server timestamp.</summary>
    public Task<GymPlanChangeStatus> ArchivePlanAsync(int gymId, string actorId, Guid revision, long planId, CancellationToken ct)
    {
        ValidateProfileScope(gymId, actorId, revision);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(planId);
        return repository.ArchivePlanAsync(gymId, actorId, revision, planId, clock.GetUtcNow().ToUniversalTime(), ct);
    }

    /// <summary>Returns the ficha's current plan, including archived plans that remain assigned.</summary>
    public async Task<StudentGymPlanResponse?> ReadStudentPlanAsync(int gymId, string actorId, Guid revision, int studentId, CancellationToken ct)
    {
        ValidateProfileScope(gymId, actorId, revision);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(studentId);
        var (exists, plan) = await repository.ReadStudentPlanAsync(gymId, actorId, revision, studentId, ct);
        return exists ? new StudentGymPlanResponse(studentId, plan is null ? null : mapper.Map<GymPlanResponse>(plan)) : null;
    }

    /// <summary>Sets or clears a student's explicit plan assignment.</summary>
    public Task<GymPlanChangeStatus> SetStudentPlanAsync(int gymId, string actorId, Guid revision, int studentId, long? planId, CancellationToken ct)
    {
        ValidateProfileScope(gymId, actorId, revision);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(studentId);
        if (planId is <= 0) throw new ArgumentOutOfRangeException(nameof(planId));
        return repository.SetStudentPlanAsync(gymId, actorId, revision, studentId, planId, ct);
    }
}
