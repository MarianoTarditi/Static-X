using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Persists offline reports independently of authoritative admission and visit records.</summary>
public sealed partial class ReceptionRepository
{
    /// <summary>Stores a same-gym report once or returns its current state on exact replay.</summary>
    public async Task<ReceptionOfflineRecord?> ReceiveOfflineAsync(AccountRole role, Guid revision, ReceptionOfflineRecord record,
        CancellationToken cancellationToken)
    {
        EnsureOfflineStaffRole(role);
        await using var tx = await context.Database.BeginTransactionAsync(cancellationToken);
        await LockAndAuthorizeAsync(record.GymId, role, record.ReceivedBy, revision, cancellationToken);
        var records = context.Set<ReceptionOfflineRecord>();
        var existing = await records.SingleOrDefaultAsync(row => row.GymId == record.GymId &&
            row.DeviceId == record.DeviceId && row.EventId == record.EventId, cancellationToken);
        if (existing is not null)
        {
            if (existing.StudentId != record.StudentId || existing.Kind != record.Kind || existing.CapturedAt != record.CapturedAt)
                throw new ReceptionOfflineConflictException("The offline reception event ID is already bound to another report.");
            return existing;
        }

        if (!await context.Set<ReceptionDevice>().AnyAsync(row => row.Id == record.DeviceId && row.GymId == record.GymId &&
                row.RevokedAt == null, cancellationToken) ||
            !await context.Alumnos.AnyAsync(row => row.Id == record.StudentId && row.GymId == record.GymId, cancellationToken))
            return null;

        records.Add(record);
        await context.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);
        return record;
    }

    /// <summary>Returns a bounded page of pending reports for a live selected staff membership.</summary>
    public async Task<IReadOnlyList<ReceptionOfflineRecord>> ListPendingOfflineAsync(int gymId, AccountRole role, string actorId,
        Guid revision, long afterId, CancellationToken cancellationToken)
    {
        EnsureOfflineStaffRole(role);
        if (!await HasLiveMembershipAsync(gymId, role, actorId, revision, cancellationToken) ||
            !await context.Gimnasios.AnyAsync(row => row.Id == gymId && row.IsEnabled, cancellationToken))
            throw new UnauthorizedAccessException();
        return await context.Set<ReceptionOfflineRecord>().AsNoTracking()
            .Where(row => row.GymId == gymId && row.Disposition == null && row.Id > afterId)
            .OrderBy(row => row.Id).Take(50).ToArrayAsync(cancellationToken);
    }

    /// <summary>Records a single immutable review decision and returns it for exact retries.</summary>
    public async Task<ReceptionOfflineRecord?> ReviewOfflineAsync(int gymId, AccountRole role, string actorId, Guid revision,
        long id, string disposition, DateTimeOffset now, CancellationToken cancellationToken)
    {
        EnsureOfflineStaffRole(role);
        await using var tx = await context.Database.BeginTransactionAsync(cancellationToken);
        await LockAndAuthorizeAsync(gymId, role, actorId, revision, cancellationToken);
        var row = await context.Set<ReceptionOfflineRecord>().SingleOrDefaultAsync(item => item.GymId == gymId && item.Id == id, cancellationToken);
        if (row is null) return null;
        if (row.Disposition is not null)
        {
            if (row.Disposition != disposition) throw new ReceptionOfflineConflictException("The offline reception report has already been reviewed.");
            return row;
        }

        row.Disposition = disposition;
        row.ReviewedBy = actorId;
        row.ReviewedAt = now;
        await context.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);
        return row;
    }

    /// <summary>Restricts the offline queue to reception staff roles.</summary>
    private static void EnsureOfflineStaffRole(AccountRole role)
    {
        if (role is not (AccountRole.GymAdmin or AccountRole.Trainer)) throw new UnauthorizedAccessException();
    }
}
