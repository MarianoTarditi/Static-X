using Entity;

namespace DAL.Repositories.Implementation;

internal static class TrainerCoachingScope
{
    /// <summary>Applies the gym filter and optional trainer assignment constraint.</summary>
    internal static IQueryable<Student> Apply(StaticXDbContext context, IQueryable<Student> students, int gymId, TrainerStudentScope? trainer) =>
        trainer is null ? students.Where(student => student.GymId == gymId) : AssignedStudents(context, students, gymId, trainer.AccountId, trainer.Revision);

    /// <summary>Limits coaching queries to live trainer assignments in the selected gym.</summary>
    internal static IQueryable<Student> AssignedStudents(StaticXDbContext context, IQueryable<Student> students, int gymId,
        string actor, Guid? revision = null) => students.Where(student => student.GymId == gymId &&
            context.Set<StudentTrainerAssignment>().Any(row => row.GymId == gymId && row.StudentId == student.Id && row.TrainerAccountId == actor) &&
            context.Gimnasios.Any(gym => gym.Id == gymId && gym.IsEnabled) &&
            context.GymMemberships.Any(member => member.GymId == gymId && member.AccountId == actor && member.Role == AccountRole.Trainer &&
                (revision == null || member.Revision == revision) && member.IsAccepted && member.IsEnabled && !member.IsBlocked && !member.StudentAccessSuspended) &&
            context.Users.Any(person => person.Id == actor && person.IsEnabled && person.EmailConfirmed));
}
