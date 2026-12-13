using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Persists public trial inquiries and reads them for platform operators.</summary>
public sealed partial class GymRepository
{
    /// <summary>Stores one request per key and allows only an exact replay.</summary>
    public async Task AddTrialRequestAsync(GymTrialRequest request, CancellationToken cancellationToken)
    {
        context.Add(request);
        try { await context.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateException)
        {
            context.Entry(request).State = EntityState.Detached;
            var existing = await context.Set<GymTrialRequest>().AsNoTracking()
                .SingleOrDefaultAsync(row => row.Id == request.Id, cancellationToken);
            if (existing is null) throw;
            if (existing.GymName != request.GymName || existing.WhatsApp != request.WhatsApp)
                throw new InvalidOperationException("Trial request key conflicts with an existing submission.");
        }
    }

    /// <summary>Reads a bounded newest-first page after checking persisted platform authority.</summary>
    public async Task<(GymTrialRequest[] Items, int TotalCount)> ListTrialRequestsAsync(string actorId, int skip, int take, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
        await RequirePlatformAsync(actorId, cancellationToken);
        var rows = context.Set<GymTrialRequest>().AsNoTracking();
        var total = await rows.CountAsync(cancellationToken);
        var items = await rows.OrderByDescending(row => row.CreatedAtUtc).ThenByDescending(row => row.Id)
            .Skip(skip).Take(take).ToArrayAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return (items, total);
    }
}
