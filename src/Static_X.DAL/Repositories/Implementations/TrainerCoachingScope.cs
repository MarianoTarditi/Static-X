using Entity;

namespace DAL.Repositories.Implementation;

internal static class TrainerCoachingScope
{
    /// <summary>Applies the gym filter and, for trainers, revalidates the live selected Trainer membership; assignment never limits access.</summary>
    internal static IQueryable<Student> Apply(StaticXDbContext context, IQueryable<Student> students, int gymId, TrainerStudentScope? trainer) =>
        trainer is null ? students.Where(student => student.GymId == gymId) : LiveTrainerStudents(context, students, gymId, trainer.AccountId, trainer.Revision);

    /// <summary>Returns every same-gym student while the acting Trainer membership, person and gym remain live.</summary>
    internal static IQueryable<Student> LiveTrainerStudents(StaticXDbContext context, IQueryable<Student> students, int gymId,
        string actor, Guid? revision = null) => students.Where(student => student.GymId == gymId &&
            context.Gimnasios.Any(gym => gym.Id == gymId && gym.IsEnabled) &&
            context.GymMemberships.Any(member => member.GymId == gymId && member.AccountId == actor && member.Role == AccountRole.Trainer &&
                (revision == null || member.Revision == revision) && member.IsAccepted && member.IsEnabled && !member.IsBlocked && !member.StudentAccessSuspended) &&
            context.Users.Any(person => person.Id == actor && person.IsEnabled && person.EmailConfirmed));

    /// <summary>Returns every same-gym student while the acting GymAdmin or Trainer membership, person and gym remain live (routine staff scope).</summary>
    internal static IQueryable<Student> LiveStaffStudents(StaticXDbContext context, IQueryable<Student> students, int gymId,
        string actor, Guid? revision = null) => students.Where(student => student.GymId == gymId &&
            context.Gimnasios.Any(gym => gym.Id == gymId && gym.IsEnabled) &&
            context.GymMemberships.Any(member => member.GymId == gymId && member.AccountId == actor &&
                (member.Role == AccountRole.Trainer || member.Role == AccountRole.GymAdmin) &&
                (revision == null || member.Revision == revision) && member.IsAccepted && member.IsEnabled && !member.IsBlocked && !member.StudentAccessSuspended) &&
            context.Users.Any(person => person.Id == actor && person.IsEnabled && person.EmailConfirmed));
}
