using BLL.DTOs.Students;

namespace BLL;

/// <summary>Validates and exposes explicit trainer assignments for student fichas.</summary>
public sealed partial class StudentService
{
    /// <summary>Returns the saved assignment or the unassigned state for an existing ficha.</summary>
    public async Task<StudentTrainerResponse?> ReadTrainerAssignmentAsync(int gymId, string actorId, Guid revision, int studentId, CancellationToken ct)
    {
        ValidateAssignmentScope(gymId, actorId, revision, studentId);
        var result = await repository.ReadTrainerAssignmentAsync(gymId, actorId, revision, studentId, ct);
        if (!result.StudentExists) return null;
        return result.Assignment is { } assignment ? mapper.Map<StudentTrainerResponse>(assignment) : new StudentTrainerResponse(studentId, null);
    }

    /// <summary>Validates the trainer identifier and replaces the current assignment.</summary>
    public Task<bool> AssignTrainerAsync(int gymId, string actorId, Guid revision, int studentId, AssignTrainerRequest request, CancellationToken ct)
    {
        ValidateAssignmentScope(gymId, actorId, revision, studentId);
        var trainer = request?.TrainerAccountId;
        if (!IsAssignmentIdentifier(trainer)) throw new ArgumentException("Invalid trainer account identifier.", nameof(request));
        return repository.SetTrainerAssignmentAsync(gymId, actorId, revision, studentId, trainer, ct);
    }

    /// <summary>Clears the assignment for an existing ficha.</summary>
    public Task<bool> ClearTrainerAssignmentAsync(int gymId, string actorId, Guid revision, int studentId, CancellationToken ct)
    {
        ValidateAssignmentScope(gymId, actorId, revision, studentId);
        return repository.SetTrainerAssignmentAsync(gymId, actorId, revision, studentId, null, ct);
    }

    /// <summary>Validates the trusted administrator context and ficha identifier.</summary>
    private static void ValidateAssignmentScope(int gymId, string actorId, Guid revision, int studentId)
    {
        if (gymId <= 0 || revision == Guid.Empty || !IsAssignmentIdentifier(actorId)) throw new UnauthorizedAccessException();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(studentId);
    }

    /// <summary>Checks opaque account identifiers without normalizing them.</summary>
    private static bool IsAssignmentIdentifier(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= 450 && !value.Any(char.IsControl);
}
