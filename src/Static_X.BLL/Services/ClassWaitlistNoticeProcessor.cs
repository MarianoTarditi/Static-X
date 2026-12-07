using BLL.Services.Interfaces;
using DAL.Repositories.Interfaces;

namespace BLL;

/// <summary>Exercises bounded durable notice processing with an explicitly supplied simulation transport.</summary>
public sealed class ClassWaitlistNoticeProcessor : IClassWaitlistNoticeProcessor
{
    private readonly IClassScheduleRepository repository;
    private readonly IClassWaitlistNoticeTransport transport;

    /// <summary>Receives scoped persistence and a simulation transport without registering runtime automation.</summary>
    public ClassWaitlistNoticeProcessor(IClassScheduleRepository repository, IClassWaitlistNoticeTransport transport)
    {
        this.repository = repository;
        this.transport = transport;
    }

    /// <summary>Processes at most sixteen claims for one explicit gym without holding a write transaction across transport.</summary>
    public async Task<int> ProcessAsync(int gymId, int limit, CancellationToken cancellationToken)
    {
        if (gymId <= 0) throw new ArgumentOutOfRangeException(nameof(gymId));
        if (limit is < 1 or > 16) throw new ArgumentOutOfRangeException(nameof(limit));
        var processed = 0;
        for (var i = 0; i < limit; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var claim = await repository.ClaimWaitlistNoticeAsync(gymId, cancellationToken);
            if (claim is null) break;
            processed++;
            if (!await repository.RecheckWaitlistNoticeAsync(claim, cancellationToken)) continue;
            var simulated = false;
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(10));
                await transport.SimulateAsync(claim.GymId, claim.OfferId, timeout.Token).WaitAsync(timeout.Token);
                simulated = true;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception)
            {
                // Do not persist provider messages or contact data. An interrupted completion recovers through the lease.
            }
            await repository.CompleteWaitlistNoticeAsync(claim, simulated, cancellationToken);
        }
        return processed;
    }
}
