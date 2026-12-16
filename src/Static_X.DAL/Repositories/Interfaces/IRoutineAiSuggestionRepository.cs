using DAL.Repositories.Models;
using Entity;

namespace DAL.Repositories.Interfaces;

public interface IRoutineAiSuggestionRepository
{
    Task<RoutineAiSuggestionWriteOutcome> InsertGeneratedAsync(int gymId, string requesterId, int studentId,
        RoutineAiSuggestion suggestion, CancellationToken cancellationToken, Guid? membershipRevision = null);
    Task<RoutineAiSuggestion?> FindAsync(int gymId, string requesterId, int studentId, Guid suggestionId,
        CancellationToken cancellationToken, Guid? membershipRevision = null);
    Task<RoutineAiSuggestionWriteOutcome> DiscardAsync(int gymId, string requesterId, int studentId, Guid suggestionId,
        CancellationToken cancellationToken, Guid? membershipRevision = null);
}
