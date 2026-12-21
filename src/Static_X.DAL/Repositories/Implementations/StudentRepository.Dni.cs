using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Persists optional DNI lookup values inside the selected gym.</summary>
public sealed partial class StudentRepository
{
    /// <summary>Returns only presence for a student record covered by live administrator authority.</summary>
    public async Task<bool?> ReadStudentDniAsync(int gymId, string actorId, Guid revision, int studentId, CancellationToken cancellationToken)
    {
        var authority = DniEditorScope(gymId, actorId, revision);
        var configured = await context.Alumnos.Where(s => s.GymId == gymId && s.Id == studentId && s.DeletedAt == null && authority.Any())
            .Select(s => (bool?)(s.DniLookup != null)).SingleOrDefaultAsync(cancellationToken);
        if (configured is null && !await authority.AnyAsync(cancellationToken)) throw new UnauthorizedAccessException();
        return configured;
    }

    /// <summary>Serializes assignment and clearing with admission and rejects a same-gym duplicate.</summary>
    public async Task<bool?> SetStudentDniAsync(int gymId, string actorId, Guid revision, int studentId, string? lookup,
        CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        if (await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken) != 1 ||
            !await DniEditorScope(gymId, actorId, revision).AnyAsync(cancellationToken)) throw new UnauthorizedAccessException();
        var students = context.Alumnos.Where(s => s.GymId == gymId && s.DeletedAt == null);
        var student = await students.SingleOrDefaultAsync(s => s.Id == studentId, cancellationToken);
        if (student is null) return null;
        if (lookup is not null && await students.AnyAsync(s => s.Id != studentId && s.DniLookup == lookup, cancellationToken)) return false;
        student.DniLookup = lookup;
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Scopes DNI editing to an enabled gym and its live selected administrator membership.</summary>
    private IQueryable<GymMembership> DniEditorScope(int gymId, string actorId, Guid revision) =>
        context.GymMemberships.Where(member => member.GymId == gymId && member.AccountId == actorId && member.Revision == revision &&
            member.Role == AccountRole.GymAdmin && member.IsAccepted && member.IsEnabled && !member.IsBlocked &&
            !member.StudentAccessSuspended && context.Gimnasios.Any(gym => gym.Id == gymId && gym.IsEnabled));
}
