using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Previews existing email conflicts and creates eligible records in the selected gym.</summary>
public sealed partial class StudentRepository
{
    /// <summary>Checks live administrator authority and persists the eligible rows and registration movements together.</summary>
    public async Task<IReadOnlyDictionary<string, int?>> ImportAsync(int gymId, string actorId, Guid revision,
        IReadOnlyList<Student> candidates, bool confirm, CancellationToken ct)
    {
        await using var transaction = confirm ? await context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct) : null;
        if (confirm && await TenantAccountLock.AcquireAsync(context, gymId, ct) != 1) throw new UnauthorizedAccessException();
        if (!await context.Gimnasios.AnyAsync(g => g.Id == gymId && g.IsEnabled &&
            context.GymMemberships.Any(m => m.GymId == g.Id && m.AccountId == actorId && m.Revision == revision &&
                m.Role == AccountRole.GymAdmin && m.IsAccepted && m.IsEnabled && !m.IsBlocked && !m.StudentAccessSuspended) &&
            context.Users.Any(person => person.Id == actorId && person.IsEnabled && person.EmailConfirmed), ct))
            throw new UnauthorizedAccessException();

        var outcomes = new Dictionary<string, int?>(StringComparer.Ordinal);
        if (candidates.Count == 0) return outcomes;
        var emails = candidates.Select(student => student.Email).ToArray();
        var existing = await context.Alumnos.Where(student => student.GymId == gymId && emails.Contains(student.Email))
            .Select(student => student.Email).ToArrayAsync(ct);
        foreach (var email in existing) outcomes[email] = null;
        if (!confirm) return outcomes;

        var created = candidates.Where(student => !outcomes.ContainsKey(student.Email)).ToArray();
        foreach (var student in created)
        {
            student.GymId = gymId;
            context.Alumnos.Add(student);
            AddMovement(student, StudentMovementKind.Registration);
        }
        await context.SaveChangesAsync(ct);
        await transaction!.CommitAsync(ct);
        foreach (var student in created) outcomes[student.Email] = student.Id;
        return outcomes;
    }
}
