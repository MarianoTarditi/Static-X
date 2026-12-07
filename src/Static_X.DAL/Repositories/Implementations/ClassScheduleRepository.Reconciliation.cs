using Entity;
using Microsoft.EntityFrameworkCore;
using System.Data;

namespace DAL.Repositories.Implementation;

/// <summary>Reconciles bounded waitlist offer batches under the tenant mutex.</summary>
public sealed partial class ClassScheduleRepository
{
    /// <summary>Finds the next persisted class requiring a reconciliation attempt.</summary>
    public Task<Guid?> ReadNextReconciliationClassAsync(int gymId, Guid? afterClassId, CancellationToken cancellationToken) =>
        ReconciliationClasses(gymId, afterClassId, clock.GetUtcNow().ToUniversalTime())
            .OrderBy(s => s.Id).Select(s => (Guid?)s.Id).FirstOrDefaultAsync(cancellationToken);

    /// <summary>Seeks past every attempted class, including failing and ineligible classes, without deep offsets.</summary>
    private IQueryable<GymClassSession> ReconciliationClasses(int gymId, Guid? afterClassId, DateTimeOffset now)
    {
        var sessions = context.GymClassSessions.AsNoTracking().Where(s => s.GymId == gymId &&
            context.Gimnasios.Any(g => g.Id == gymId && g.IsEnabled));
        if (afterClassId is { } cursor) sessions = sessions.Where(s => s.Id.CompareTo(cursor) > 0);
        return sessions.Where(s => context.ClassWaitlistHolds.Any(h => h.GymId == gymId && h.ClassId == s.Id && h.ClosedAt == null) ||
            (!s.IsCancelled && s.StartsAt > now && context.ClassWaitlistEntries.Any(e =>
                e.GymId == gymId && e.ClassId == s.Id && e.ClosedAt == null)));
    }

    /// <summary>Closes due offers and stages FIFO holds without confirming seats.</summary>
    public async Task<int> ReconcileWaitlistAsync(int gymId, Guid classId, Func<DateTimeOffset, DateOnly> businessDate,
        CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        if (await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken) != 1 ||
            !await context.Gimnasios.AnyAsync(g => g.Id == gymId && g.IsEnabled, cancellationToken)) return 0;
        var session = await context.GymClassSessions.AsNoTracking()
            .SingleOrDefaultAsync(s => s.GymId == gymId && s.Id == classId, cancellationToken);
        if (session is null) return 0;
        // Never carry a pre-lock clock, eligibility or capacity decision into the transaction.
        var now = clock.GetUtcNow().ToUniversalTime();
        var live = LiveHolds(gymId, now);
        var due = await DueOffers(gymId, classId, session.IsCancelled || session.StartsAt <= now, now)
            .ToListAsync(cancellationToken);
        var ids = due.Select(h => h.EntryId).ToArray();
        var entries = await context.ClassWaitlistEntries.Where(e => e.GymId == gymId && e.ClassId == classId && ids.Contains(e.Id))
            .ToDictionaryAsync(e => e.Id, cancellationToken);
        foreach (var hold in due)
            CloseOffer(hold, entries[hold.EntryId], now, session.IsCancelled
                ? ClassWaitlistHoldClosureReason.ClassCancelled : ClassWaitlistHoldClosureReason.Expired);
        // Release filtered unique open-hold keys before staging replacements; both saves share one rollback boundary.
        if (due.Count > 0) await context.SaveChangesAsync(cancellationToken);
        var issued = 0;
        if (!session.IsCancelled && session.StartsAt > now)
        {
            var occupied = await ActiveBookings(gymId, classId).CountAsync(cancellationToken) +
                await live.CountAsync(h => h.ClassId == classId, cancellationToken);
            var available = Math.Clamp(session.Capacity - occupied, 0, 16);
            if (available > 0)
            {
                var candidates = await EligibleWaiters(gymId, classId, businessDate(now)).Take(available).ToListAsync(cancellationToken);
                var deadline = now.AddMinutes(30);
                foreach (var entry in candidates)
                {
                    var offerId = Guid.NewGuid();
                    context.ClassWaitlistHolds.Add(new ClassWaitlistHold { Id = offerId, GymId = gymId, ClassId = classId,
                        EntryId = entry.Id, StudentId = entry.StudentId, IssuedAt = now,
                        ExpiresAt = deadline < session.StartsAt ? deadline : session.StartsAt });
                    context.ClassWaitlistNotices.Add(new ClassWaitlistNotice { GymId = gymId, OfferId = offerId,
                        CreatedAt = now, NextAttemptAt = now });
                }
                issued = candidates.Count;
                if (issued > 0) await context.SaveChangesAsync(cancellationToken);
            }
        }
        await transaction.CommitAsync(cancellationToken);
        return due.Count + issued;
    }

    /// <summary>Bounds unresolved due closures, including offers whose occurrence has already started.</summary>
    private IQueryable<ClassWaitlistHold> DueOffers(int gymId, Guid classId, bool closedClass, DateTimeOffset now)
    {
        var live = LiveHolds(gymId, now);
        return context.ClassWaitlistHolds.Where(h => h.GymId == gymId && h.ClassId == classId && h.ClosedAt == null &&
            (closedClass || !live.Any(active => active.Id == h.Id))).OrderBy(h => h.Id).Take(32);
    }
}
