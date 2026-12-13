using System.Data;
using DAL.Repositories.Interfaces;
using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Reads scoped agenda pages and serializes class writes with live authority and overlap checks.</summary>
public sealed partial class ClassScheduleRepository : IClassScheduleRepository
{
    private readonly StaticXDbContext context;
    private readonly TimeProvider clock;

    /// <summary>Receives the scoped persistence context and write clock.</summary>
    public ClassScheduleRepository(StaticXDbContext context, TimeProvider clock)
    {
        this.context = context;
        this.clock = clock;
    }

    /// <summary>Counts and pages same-gym occurrences intersecting the half-open UTC window.</summary>
    public async Task<(IReadOnlyList<GymClassSession> Items, int TotalCount)> ReadAgendaAsync(int gymId, DateTimeOffset fromUtc, DateTimeOffset toUtc,
        int skip, int take, bool includeCancelled, CancellationToken cancellationToken)
    {
        var matches = MatchingOccurrences(gymId, fromUtc, toUtc);
        if (!includeCancelled) matches = matches.Where(s => !s.IsCancelled);

        var totalCount = await matches.CountAsync(cancellationToken);
        var items = await PageOccurrences(matches, skip, take).ToListAsync(cancellationToken);
        return (items, totalCount);
    }

    /// <summary>Counts and pages classes assigned to the live selected trainer, including cancellations.</summary>
    public async Task<(IReadOnlyList<GymClassSession> Items, int TotalCount)?> ReadTrainerAgendaAsync(int gymId, string trainerId,
        Guid revision, DateTimeOffset fromUtc, DateTimeOffset toUtc, int skip, int take, CancellationToken cancellationToken)
    {
        var authorized = EligibleMembership(gymId, trainerId, AccountRole.Trainer).Where(member => member.Revision == revision &&
            context.Gimnasios.Any(gym => gym.Id == member.GymId && gym.IsEnabled) &&
            context.Users.Any(person => person.Id == member.AccountId && person.IsEnabled && person.EmailConfirmed));
        var matches = MatchingOccurrences(gymId, fromUtc, toUtc).Where(session => session.TrainerAccountId == trainerId);
        var total = await authorized.Select(_ => (int?)matches.Count()).SingleOrDefaultAsync(cancellationToken);
        if (total is null) return null;
        var items = await PageOccurrences(matches.Where(_ => authorized.Any()), skip, take).ToListAsync(cancellationToken);
        return (items, total.Value);
    }

    /// <summary>Projects bounded non-cancelled agenda rows and their remaining seats without loading booking records.</summary>
    public async Task<(IReadOnlyList<StudentClassAgendaProjection> Items, int TotalCount)> ReadStudentAgendaAsync(int gymId,
        DateTimeOffset fromUtc, DateTimeOffset toUtc, int skip, int take, CancellationToken cancellationToken)
    {
        var matches = MatchingOccurrences(gymId, fromUtc, toUtc).Where(s => !s.IsCancelled);
        var activeBookings = context.ClassBookings.Where(b => b.GymId == gymId && b.ReleasedAt == null);
        var holds = LiveHolds(gymId, clock.GetUtcNow().ToUniversalTime());
        var totalCount = await matches.CountAsync(cancellationToken);
        var page = from session in PageOccurrences(matches, skip, take)
                   let remaining = session.Capacity - activeBookings.Count(b => b.ClassId == session.Id) - holds.Count(h => h.ClassId == session.Id)
                   select new StudentClassAgendaProjection(session.Id, session.Name, session.StartsAt, session.EndsAt,
                       session.Capacity, session.Room, remaining < 0 ? 0 : remaining);
        return (await page.ToListAsync(cancellationToken), totalCount);
    }

    /// <summary>Scopes read-only occurrences to the selected gym and half-open UTC window.</summary>
    private IQueryable<GymClassSession> MatchingOccurrences(int gymId, DateTimeOffset fromUtc, DateTimeOffset toUtc) =>
        context.GymClassSessions.AsNoTracking().Where(s => s.GymId == gymId && s.StartsAt < toUtc && s.EndsAt > fromUtc);

    /// <summary>Bounds a page by the stable agenda order.</summary>
    private static IQueryable<GymClassSession> PageOccurrences(IQueryable<GymClassSession> matches, int skip, int take) =>
        matches.OrderBy(s => s.StartsAt).ThenBy(s => s.Id).Skip(skip).Take(take);

    /// <summary>Applies a new schedule, a revision-bound replacement, or a revision-bound cancellation.</summary>
    public async Task<(ClassScheduleWriteStatus Status, GymClassSession? Session)> WriteAsync(int gymId, string actorId,
        Guid membershipRevision, Guid? id, Guid? expectedRevision, GymClassSession? changes, CancellationToken cancellationToken)
    {
        // The existing gym mutex orders cooperative writers without cross-gym serializable range locks.
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        if (!await LockAndAuthorizeAsync(gymId, actorId, membershipRevision, AccountRole.GymAdmin, cancellationToken))
            return (ClassScheduleWriteStatus.Forbidden, null);

        var sessions = context.GymClassSessions.Where(s => s.GymId == gymId);
        var current = id is { } target
            ? await sessions.SingleOrDefaultAsync(s => s.Id == target, cancellationToken)
            : null;
        if (id.HasValue && current is null) return (ClassScheduleWriteStatus.NotFound, null);
        if (current is not null && (current.Revision != expectedRevision || (current.IsCancelled && changes is not null)))
            return (ClassScheduleWriteStatus.Conflict, null);

        if (changes is not null)
        {
            var trainerId = await EligibleMembership(gymId, changes.TrainerAccountId, AccountRole.Trainer)
                .Select(m => m.AccountId).SingleOrDefaultAsync(cancellationToken);
            if (trainerId is null) return (ClassScheduleWriteStatus.TrainerUnavailable, null);

            var active = sessions.Where(s => s.TrainerAccountId == trainerId && !s.IsCancelled);
            if (id is { } excluded) active = active.Where(s => s.Id != excluded);
            if (await active.AnyAsync(s => s.StartsAt < changes.EndsAt && s.EndsAt > changes.StartsAt, cancellationToken))
                return (ClassScheduleWriteStatus.Overlap, null);

            changes.TrainerAccountId = trainerId;
            if (current is null)
            {
                current = changes;
                current.Id = Guid.NewGuid();
                current.GymId = gymId;
                current.IsCancelled = false;
                current.Revision = Guid.NewGuid();
                context.GymClassSessions.Add(current);
            }
            else
            {
                var moves = current.StartsAt != changes.StartsAt || current.EndsAt != changes.EndsAt;
                if (moves || changes.Capacity < current.Capacity)
                {
                    var now = clock.GetUtcNow().ToUniversalTime();
                    var occupied = await ActiveBookings(gymId, current.Id).CountAsync(cancellationToken) +
                        await LiveHolds(gymId, now).CountAsync(h => h.ClassId == current.Id, cancellationToken);
                    if ((moves && occupied > 0) || changes.Capacity < occupied)
                        return (ClassScheduleWriteStatus.ActiveBookings, null);
                }
                ApplySettings(current, changes);
            }
        }
        else if (current is { IsCancelled: false })
        {
            current.IsCancelled = true;
            current.Revision = Guid.NewGuid();
            var releasedAt = clock.GetUtcNow().ToUniversalTime();
            var releasedBookings = await ActiveBookings(gymId, current.Id).ExecuteUpdateAsync(
                update => update.SetProperty(booking => booking.ReleasedAt, releasedAt), cancellationToken);
            await ActiveWaitlist(gymId, current.Id).ExecuteUpdateAsync(update => update
                .SetProperty(entry => entry.ClosedAt, releasedAt)
                .SetProperty(entry => entry.ClosureReason, ClassWaitlistClosureReason.ClassCancelled), cancellationToken);
            await context.ClassWaitlistHolds.Where(h => h.GymId == gymId && h.ClassId == current.Id && h.ClosedAt == null)
                .ExecuteUpdateAsync(update => update.SetProperty(h => h.ClosedAt, releasedAt)
                    .SetProperty(h => h.ClosureReason, ClassWaitlistHoldClosureReason.ClassCancelled), cancellationToken);
            var recipients = await EligibleMembership(gymId, AccountRole.GymAdmin)
                .Where(member => !context.Set<NotificationPreference>().Any(preference => preference.GymId == gymId &&
                    preference.AccountId == member.AccountId && !preference.ClassCancelled))
                .Select(member => member.AccountId).ToArrayAsync(cancellationToken);
            context.Set<InboxNotification>().AddRange(recipients.Select(accountId => new InboxNotification
            {
                GymId = gymId, AccountId = accountId, ClassId = current.Id, ClassCancelledAt = releasedAt, ReleasedBookings = releasedBookings
            }));
        }

        try
        {
            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return (ClassScheduleWriteStatus.Saved, current);
        }
        catch (DbUpdateConcurrencyException)
        {
            return (ClassScheduleWriteStatus.Conflict, null);
        }
    }

    /// <summary>Acquires the transaction-owned tenant mutex before rechecking live selected authority.</summary>
    private async Task<bool> LockAndAuthorizeAsync(int gymId, string actorId, Guid revision, AccountRole role,
        CancellationToken cancellationToken) =>
        await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken) == 1 &&
        await context.Gimnasios.AnyAsync(g => g.Id == gymId && g.IsEnabled, cancellationToken) &&
        await EligibleMembership(gymId, actorId, role).AnyAsync(m => m.Revision == revision, cancellationToken);

    /// <summary>Finds a live membership of the required role in the selected gym.</summary>
    private IQueryable<GymMembership> EligibleMembership(int gymId, string accountId, AccountRole role) =>
        EligibleMembership(gymId, role).Where(m => m.AccountId == accountId);

    /// <summary>Scopes eligible membership candidates to one gym and role.</summary>
    private IQueryable<GymMembership> EligibleMembership(int gymId, AccountRole role) =>
        context.GymMemberships.Where(m => m.GymId == gymId && m.Role == role &&
            m.IsAccepted && m.IsEnabled && !m.IsBlocked && !m.StudentAccessSuspended);

    /// <summary>Replaces class settings and rotates the revision only for an actual change.</summary>
    private static void ApplySettings(GymClassSession current, GymClassSession changes)
    {
        if (current.Name == changes.Name && current.TrainerAccountId == changes.TrainerAccountId &&
            current.StartsAt == changes.StartsAt && current.EndsAt == changes.EndsAt &&
            current.Capacity == changes.Capacity && current.Room == changes.Room)
            return;

        current.Name = changes.Name;
        current.TrainerAccountId = changes.TrainerAccountId;
        current.StartsAt = changes.StartsAt;
        current.EndsAt = changes.EndsAt;
        current.Capacity = changes.Capacity;
        current.Room = changes.Room;
        current.Revision = Guid.NewGuid();
    }
}
