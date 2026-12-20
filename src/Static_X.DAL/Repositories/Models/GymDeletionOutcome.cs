namespace DAL.Repositories.Models;

/// <summary>The persisted result of a logical gym deletion attempt.</summary>
public enum GymDeletionOutcome
{
    NotFound = 0,
    NotSuspended = 1,
    Deleted = 2,
}
