using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Reconstructs the active roster at covered date boundaries.</summary>
public sealed partial class StudentRepository
{
    /// <summary>Counts the opening cohort and its intersection with the closing roster.</summary>
    public async Task<(long Opening, long Retained)> CountRetentionAsync(int gymId, string actorId, Guid revision,
        DateOnly opening, DateOnly afterClose, CancellationToken cancellationToken)
    {
        var openingRoster = ActiveBefore(gymId, opening);
        var closingRoster = ActiveBefore(gymId, afterClose);
        var counts = await AuthorizedMovementGym(gymId, actorId, revision).Select(_ => new
        {
            Opening = openingRoster.LongCount(),
            Retained = openingRoster.LongCount(id => closingRoster.Contains(id))
        }).SingleOrDefaultAsync(cancellationToken) ?? throw new UnauthorizedAccessException();
        return (counts.Opening, counts.Retained);
    }

    /// <summary>Infers the state just before a date from the next transition or the unchanged current state.</summary>
    private IQueryable<int> ActiveBefore(int gymId, DateOnly date) =>
        from student in context.Alumnos
        where student.GymId == gymId
        let nextWasDeactivation = context.Set<StudentMovement>()
            .Where(movement => movement.GymId == gymId && movement.StudentId == student.Id && movement.BusinessDate >= date)
            .OrderBy(movement => movement.BusinessDate).ThenBy(movement => movement.Id)
            .Select(movement => (bool?)(movement.Kind == StudentMovementKind.Deactivation)).FirstOrDefault()
        where nextWasDeactivation ?? student.IsActive
        select student.Id;
}
