using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Resolves explicit same-gym student targets for initial bulk invitations.</summary>
public sealed partial class ActivationRepository
{
    /// <summary>Reads selected active fichas and their existing invitation state without writing to the outbox.</summary>
    public async Task<IReadOnlyDictionary<int, (string Name, string Email, bool AlreadyInvited)>> ReadStudentInvitationPreviewAsync(int gymId, string actorId, Guid revision, int[] studentIds, CancellationToken ct)
    {
        var rows = await (from gym in BulkInvitationGym(gymId, actorId, revision)
                          join student in context.Alumnos.Where(s => s.IsActive && studentIds.Contains(s.Id)) on gym.Id equals student.GymId into matches
                          from student in matches.DefaultIfEmpty()
                          select new
                          {
                              Id = (int?)student.Id, Name = student.FirstName + " " + student.LastName, student.Email,
                              AlreadyInvited = student.AccountId != null || context.TenantInvitationRequests.Any(r => r.GymId == gym.Id && r.StudentId == student.Id)
                          }).ToArrayAsync(ct);
        if (rows.Length == 0) throw new UnauthorizedAccessException();
        return rows.Where(r => r.Id.HasValue).ToDictionary(r => r.Id!.Value, r => (r.Name, r.Email, r.AlreadyInvited));
    }

    /// <summary>Reads active selected fichas together with the administrator authority check.</summary>
    public async Task<IReadOnlyDictionary<int, string>> ReadBulkInvitationTargetsAsync(int gymId, string actorId, Guid revision, int[] studentIds, CancellationToken ct)
    {
        var rows = await (from gym in BulkInvitationGym(gymId, actorId, revision)
                          join student in context.Alumnos.Where(s => s.IsActive && studentIds.Contains(s.Id)) on gym.Id equals student.GymId into matches
                          from student in matches.DefaultIfEmpty()
                          select new { Id = (int?)student.Id, student.Email }).ToArrayAsync(ct);
        if (rows.Length == 0) throw new UnauthorizedAccessException();
        return rows.Where(r => r.Id.HasValue).ToDictionary(r => r.Id!.Value, r => r.Email);
    }

    /// <summary>Queues one initial invitation using the existing activation transaction and outbox.</summary>
    public async Task<Account?> InviteBulkStudentAsync(int gymId, string actorId, Guid revision, string key, string email, int studentId,
        string tokenHash, Guid invitationId, string protectedToken, DateTimeOffset now, DateTimeOffset expiresAt, CancellationToken ct)
    {
        try
        {
            return await InviteCoreAsync(gymId, key, email, AccountRole.Student, studentId, tokenHash, invitationId, protectedToken, now, expiresAt, ct, actorId, revision);
        }
        finally
        {
            // Each row has its own transaction; do not carry tracked state into a later row.
            context.ChangeTracker.Clear();
        }
    }

    /// <summary>Scopes bulk invitations to a live selected gym administrator.</summary>
    private IQueryable<Gym> BulkInvitationGym(int gymId, string actorId, Guid revision) => context.Gimnasios.Where(gym => gym.Id == gymId && gym.IsEnabled &&
        context.GymMemberships.Any(member => member.GymId == gym.Id && member.AccountId == actorId && member.Revision == revision &&
            member.Role == AccountRole.GymAdmin && member.IsAccepted && member.IsEnabled && !member.IsBlocked && !member.StudentAccessSuspended) &&
        context.Users.Any(person => person.Id == actorId && person.IsEnabled && person.EmailConfirmed));
}
