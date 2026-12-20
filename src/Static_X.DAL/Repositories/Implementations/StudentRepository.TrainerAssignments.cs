using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Persists explicit trainer assignments scoped to the student's gym.</summary>
public sealed partial class StudentRepository
{
    /// <summary>Reads the assignment and distinguishes an unassigned ficha from a missing ficha.</summary>
    public async Task<(bool StudentExists, StudentTrainerAssignment? Assignment)> ReadTrainerAssignmentAsync(int gymId,
        string actorId, Guid revision, int studentId, CancellationToken ct)
    {
        var result = await (from gym in AssignmentAdminGym(gymId, actorId, revision)
                            join student in context.Alumnos.Where(row => row.Id == studentId && row.DeletedAt == null) on gym.Id equals student.GymId into students
                            from student in students.DefaultIfEmpty()
                            join assignment in context.Set<StudentTrainerAssignment>().AsNoTracking().Where(row => row.StudentId == studentId)
                                on gym.Id equals assignment.GymId into assignments
                            from assignment in assignments.DefaultIfEmpty()
                            select new { StudentExists = student != null, Assignment = assignment }).SingleOrDefaultAsync(ct)
            ?? throw new UnauthorizedAccessException();
        return (result.StudentExists, result.Assignment);
    }

    /// <summary>Assigns one eligible trainer or clears a ficha's assignment under the tenant lock.</summary>
    public async Task<bool> SetTrainerAssignmentAsync(int gymId, string actorId, Guid revision, int studentId,
        string? trainerAccountId, CancellationToken ct)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        if (await TenantAccountLock.AcquireAsync(context, gymId, ct) != 1 ||
            !await AssignmentAdminGym(gymId, actorId, revision).AnyAsync(ct)) throw new UnauthorizedAccessException();
        if (!await context.Alumnos.AnyAsync(row => row.GymId == gymId && row.Id == studentId && row.DeletedAt == null, ct)) return false;

        if (trainerAccountId is not null)
        {
            trainerAccountId = await (from member in context.GymMemberships
                                      join person in context.Users on member.AccountId equals person.Id
                                      where member.GymId == gymId && member.AccountId == trainerAccountId && member.Role == AccountRole.Trainer &&
                                          member.IsAccepted && member.IsEnabled && !member.IsBlocked && !member.StudentAccessSuspended &&
                                          person.IsEnabled && person.EmailConfirmed
                                      select member.AccountId).SingleOrDefaultAsync(ct);
            if (trainerAccountId is null) return false;
        }

        var assignments = context.Set<StudentTrainerAssignment>();
        var current = await assignments.SingleOrDefaultAsync(row => row.GymId == gymId && row.StudentId == studentId, ct);
        if (current is null && trainerAccountId is not null)
            assignments.Add(new StudentTrainerAssignment { GymId = gymId, StudentId = studentId, TrainerAccountId = trainerAccountId });
        else if (current is not null && trainerAccountId is null)
            assignments.Remove(current);
        else if (current is not null && trainerAccountId is not null)
            current.TrainerAccountId = trainerAccountId;

        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    /// <summary>Scopes access to the enabled gym and exact live administrator membership.</summary>
    private IQueryable<Gym> AssignmentAdminGym(int gymId, string actorId, Guid revision) =>
        context.Gimnasios.Where(gym => gym.Id == gymId && gym.IsEnabled &&
            context.GymMemberships.Any(member => member.GymId == gym.Id && member.AccountId == actorId &&
                member.Role == AccountRole.GymAdmin && member.Revision == revision && member.IsAccepted && member.IsEnabled &&
                !member.IsBlocked && !member.StudentAccessSuspended) &&
            context.Users.Any(person => person.Id == actorId && person.IsEnabled && person.EmailConfirmed));
}
