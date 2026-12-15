using BLL.DTOs.Students;
using BLL.Exceptions;

namespace BLL;

/// <summary>Manages optional DNI lookup values for authorized student record editors.</summary>
public sealed partial class StudentService
{
    /// <summary>Reads whether the trusted gym's student record has a DNI configured.</summary>
    public Task<bool?> ReadStudentDniAsync(int gymId, string actorId, Guid revision, int studentId, CancellationToken cancellationToken)
    {
        ValidateDniScope(gymId, actorId, revision, studentId);
        return repository.ReadStudentDniAsync(gymId, actorId, revision, studentId, cancellationToken);
    }

    /// <summary>Sets or clears the DNI and reports whether the requested assignment was accepted.</summary>
    public Task<bool?> SetStudentDniAsync(int gymId, string actorId, Guid revision, int studentId, StudentDniRequest request,
        CancellationToken cancellationToken)
    {
        ValidateDniScope(gymId, actorId, revision, studentId);
        ArgumentNullException.ThrowIfNull(request);
        if (request.Dni is null) return repository.SetStudentDniAsync(gymId, actorId, revision, studentId, null, cancellationToken);
        if (dniLookup is not { IsConfigured: true }) throw new StudentDniUnavailableException();
        var lookup = dniLookup.Compute(gymId, request.Dni) ?? throw new ArgumentException("Invalid DNI.", nameof(request));
        return repository.SetStudentDniAsync(gymId, actorId, revision, studentId, lookup, cancellationToken);
    }

    /// <summary>Rejects an untrusted or malformed editor scope and invalid student identifier.</summary>
    private static void ValidateDniScope(int gymId, string actorId, Guid revision, int studentId)
    {
        if (gymId <= 0 || revision == Guid.Empty || string.IsNullOrWhiteSpace(actorId) || actorId.Length > 450)
            throw new UnauthorizedAccessException();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(studentId);
    }
}
