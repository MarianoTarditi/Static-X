namespace DAL.Repositories.Models;

public enum RoutineWriteOutcome
{
    Published,
    NotFound,
    Forbidden,
    RevisionConflict,
    DuplicateName,
    Deleted
}
