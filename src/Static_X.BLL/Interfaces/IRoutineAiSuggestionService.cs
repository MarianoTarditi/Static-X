using BLL.DTOs.Students;
using Entity;

namespace BLL.Services.Interfaces;

public interface IRoutineAiSuggestionService
{
    Task<RoutineAiSuggestionResponse?> GenerateAsync(int gymId, AccountRole role, string trainerId, int studentId,
        RoutineAiBriefRequest brief, CancellationToken cancellationToken, Guid? membershipRevision = null);
    Task<bool> DiscardAsync(int gymId, AccountRole role, string trainerId, int studentId, Guid suggestionId,
        CancellationToken cancellationToken, Guid? membershipRevision = null);
}
