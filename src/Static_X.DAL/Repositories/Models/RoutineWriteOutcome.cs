namespace DAL.Repositories.Models;

public enum RoutineWriteOutcome
{
    VideoUnavailable = 100,
    Published,
    NotFound,
    Forbidden,
    RevisionConflict,
    SuggestionClosed
}
