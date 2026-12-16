using BLL.DTOs.Students;

namespace BLL.Services.Interfaces;

public interface IRoutineDraftGenerator
{
    Task<RoutineDraftGeneration> GenerateAsync(RoutineAiBriefRequest brief, CancellationToken cancellationToken);
}
