using DAL.Repositories.Interfaces;
using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Reads and updates the selected administrator's personal gym inbox.</summary>
public sealed class NotificationRepository : INotificationRepository
{
    private readonly StaticXDbContext context;

    /// <summary>Uses the scoped context shared by gym persistence operations.</summary>
    public NotificationRepository(StaticXDbContext context) => this.context = context;

    /// <summary>Counts all unread notifications and returns a bounded page under live authority.</summary>
    public async Task<(long UnreadCount, InboxNotification[] Items)> ReadAsync(int gymId, string actor, Guid revision,
        bool unreadOnly, long? beforeId, int take, CancellationToken cancellationToken)
    {
        var authority = Authority(gymId, actor, revision);
        var inbox = Inbox(gymId, actor);
        var unread = await authority.Select(_ => (long?)inbox.LongCount(row => row.ReadAt == null))
            .SingleOrDefaultAsync(cancellationToken) ?? throw new UnauthorizedAccessException();
        var page = inbox.Where(_ => authority.Any());
        if (unreadOnly) page = page.Where(row => row.ReadAt == null);
        if (beforeId is { } cursor) page = page.Where(row => row.Id < cursor);
        var items = await page.OrderByDescending(row => row.Id).Take(take).Include(row => row.CashClosing)
            .Include(row => row.Payment).ToArrayAsync(cancellationToken);
        if (items.Length == 0 && !await authority.AnyAsync(cancellationToken)) throw new UnauthorizedAccessException();
        return (unread, items);
    }

    /// <summary>Reads persisted preferences only through the live selected membership.</summary>
    public async Task<NotificationPreference?> ReadPreferencesAsync(int gymId, string actor, Guid revision, CancellationToken cancellationToken)
    {
        var result = await (from gym in Authority(gymId, actor, revision)
                            join row in context.Set<NotificationPreference>().AsNoTracking().Where(row => row.AccountId == actor)
                                on gym equals row.GymId into preferences
                            from preference in preferences.DefaultIfEmpty()
                            select new { Preference = preference }).SingleOrDefaultAsync(cancellationToken)
            ?? throw new UnauthorizedAccessException();
        return result.Preference;
    }

    /// <summary>Saves preferences under the same gym lock used when publishing notices.</summary>
    public async Task SavePreferencesAsync(NotificationPreference preference, Guid revision, CancellationToken cancellationToken,
        bool? classCancelled = null)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        if (await TenantAccountLock.AcquireAsync(context, preference.GymId, cancellationToken) != 1 ||
            !await Authority(preference.GymId, preference.AccountId, revision).AnyAsync(cancellationToken)) throw new UnauthorizedAccessException();
        var existing = await context.Set<NotificationPreference>().FindAsync([preference.AccountId, preference.GymId], cancellationToken);
        if (existing is null)
        {
            preference.ClassCancelled = classCancelled ?? true;
            context.Add(preference);
        }
        else
        {
            existing.CashClosingDiscrepancy = preference.CashClosingDiscrepancy;
            existing.PaymentVoided = preference.PaymentVoided;
            if (classCancelled is { } enabled) existing.ClassCancelled = enabled;
        }
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>Sets read time once, serializing with membership changes and notification creation.</summary>
    public async Task<bool> MarkReadAsync(int gymId, string actor, Guid revision, long? id, DateTimeOffset readAt, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        if (await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken) != 1 ||
            !await Authority(gymId, actor, revision).AnyAsync(cancellationToken)) throw new UnauthorizedAccessException();
        var inbox = Inbox(gymId, actor);
        if (id is { } itemId) inbox = inbox.Where(row => row.Id == itemId);
        var changed = await inbox.Where(row => row.ReadAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.ReadAt, readAt), cancellationToken);
        var found = id is null || changed != 0 || await inbox.AnyAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return found;
    }

    // Class-cancellation notices belong to the archived class scheduling module and stay hidden until it returns.
    /// <summary>Restricts rows to one recipient in the selected gym.</summary>
    private IQueryable<InboxNotification> Inbox(int gymId, string actor) => context.Set<InboxNotification>().AsNoTracking()
        .Where(row => row.GymId == gymId && row.AccountId == actor && row.ClassId == null);

    /// <summary>Requires a live enabled administrator membership with the selected revision.</summary>
    private IQueryable<int> Authority(int gymId, string actor, Guid revision) =>
        from member in context.GymMemberships
        join gym in context.Gimnasios on member.GymId equals gym.Id
        where gym.Id == gymId && gym.IsEnabled && member.AccountId == actor && member.Revision == revision &&
            member.Role == AccountRole.GymAdmin && member.IsAccepted && member.IsEnabled && !member.IsBlocked && !member.StudentAccessSuspended
        select gym.Id;
}
