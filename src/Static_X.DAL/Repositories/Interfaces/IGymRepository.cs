using Entity;
using DAL.Repositories.Models;

namespace DAL.Repositories.Interfaces;

public interface IGymRepository
{
    Task AddTrialRequestAsync(GymTrialRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
    Task<(GymTrialRequest[] Items, int TotalCount)> ListTrialRequestsAsync(string actorId, int skip, int take, CancellationToken cancellationToken) => throw new NotSupportedException();



    Task<GymLogo?> ReadLogoAsync(int gymId, string actorId, Guid revision, CancellationToken cancellationToken);
    Task WriteLogoAsync(int gymId, string actorId, Guid revision, GymLogo? replacement, CancellationToken cancellationToken);
    Task<Gym> ReadProfileAsync(int gymId, string actorId, Guid revision, CancellationToken cancellationToken);
    Task<Gym> WriteProfileAsync(int gymId, string actorId, Guid revision, Gym settings, CancellationToken cancellationToken);
    Task<GymAdministratorPage?> ListAdministratorsAsync(int gymId, string actorId, int offset, int pageSize, CancellationToken cancellationToken);
    Task<GymSubscriptionSnapshot?> ReadSubscriptionAsync(int gymId, string actorId, int offset, int pageSize, int paymentYear, CancellationToken cancellationToken);
    Task<GymSubscriptionEntry?> CommitSubscriptionAsync(int gymId, string actorId, Guid requestKey,
        Func<GymSubscriptionSnapshot, GymSubscriptionCommit> calculate, CancellationToken cancellationToken);
    Task<Gym> AddAsync(Gym gym, CancellationToken cancellationToken);
    Task<GymPage> ListAsync(int offset, int pageSize, CancellationToken cancellationToken);
    Task<GymPage> ListSortedAsync(int offset, int pageSize, GymListSort sort, bool descending, CancellationToken cancellationToken) =>
        sort == GymListSort.Id && !descending ? ListAsync(offset, pageSize, cancellationToken) : throw new NotSupportedException();
    Task<PendingAdministratorPage?> ListPendingAdministratorsAsync(int gymId, int offset, int pageSize, CancellationToken cancellationToken);
}
