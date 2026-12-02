using AutoMapper;
using BLL.DTOs.Students;
using BLL.Services.Interfaces;
using DAL.Repositories.Interfaces;
using Entity;

namespace BLL;

/// <summary>Authorizes dashboard queries and maps persisted counts to responses without personal data.</summary>
public sealed class DashboardService : IDashboardService
{
    private readonly IDashboardRepository repository;
    private readonly IMapper mapper;

    /// <summary>Receives the dashboard read repository and response mapper.</summary>
    public DashboardService(IDashboardRepository repository, IMapper mapper)
    {
        this.repository = repository;
        this.mapper = mapper;
    }

    /// <summary>Validates the trusted role and gym before querying student record counts.</summary>
    public async Task<DashboardResponse> GetAsync(int gymId, AccountRole actorRole, CancellationToken cancellationToken = default)
    {
        if (actorRole != AccountRole.GymAdmin || gymId <= 0)
            throw new UnauthorizedAccessException("Dashboard access requires a gym administrator and a valid gym.");
        cancellationToken.ThrowIfCancellationRequested();
        var counts = await repository.GetStudentCountsAsync(gymId, cancellationToken);
        return new DashboardResponse(mapper.Map<DashboardStudentsResponse>(counts));
    }
}
