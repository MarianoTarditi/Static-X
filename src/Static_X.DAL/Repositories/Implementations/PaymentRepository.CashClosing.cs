using DAL.Repositories.Models;
using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Stores cash snapshots under the same tenant mutex as ledger writes.</summary>
public sealed partial class PaymentRepository
{
    /// <summary>Pages persisted closings and method totals for the live administrator of the selected gym.</summary>
    public async Task<(IReadOnlyList<CashClosing> Items, int TotalCount)> CashClosingHistoryAsync(int gymId, string actorId,
        Guid membershipRevision, int skip, int take, CancellationToken cancellationToken)
    {
        var authority = AuthorizedRecentGymQuery(gymId, actorId, membershipRevision);
        var closings = context.Set<CashClosing>().AsNoTracking().Where(row => row.GymId == gymId);
        var totalCount = await authority.Select(_ => (int?)closings.Count()).SingleOrDefaultAsync(cancellationToken)
            ?? throw new UnauthorizedAccessException();
        var items = await closings.Where(_ => authority.Any()).OrderByDescending(row => row.BusinessDate)
            .Skip(skip).Take(take).Include(row => row.Methods).ToArrayAsync(cancellationToken);
        if (items.Length == 0 && !await authority.AnyAsync(cancellationToken)) throw new UnauthorizedAccessException();
        return (items, totalCount);
    }

    /// <summary>Checks live authority, replays an exact request and persists fresh totals atomically.</summary>
    public async Task<CashClosing> CloseCashAsync(CashClosing requested, Guid membershipRevision, DateTimeOffset fromUtc,
        DateTimeOffset toUtc, Action<IReadOnlyList<PaymentCollection>> finalize, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var gymId = requested.GymId;
        if (await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken) != 1 ||
            !await AuthorizedRecentGymQuery(gymId, requested.ClosedBy, membershipRevision).AnyAsync(cancellationToken))
            throw new UnauthorizedAccessException();

        var closings = context.Set<CashClosing>().AsNoTracking().Where(row => row.GymId == gymId);
        var saved = await closings.Include(row => row.Methods)
            .SingleOrDefaultAsync(row => row.RequestKey == requested.RequestKey, cancellationToken);
        if (saved is not null)
        {
            if (saved.ClosedBy != requested.ClosedBy || saved.BusinessDate != requested.BusinessDate ||
                saved.CountedCashCents != requested.CountedCashCents || saved.ExpectedCashCents != requested.ExpectedCashCents ||
                saved.Explanation != requested.Explanation)
                throw new InvalidOperationException("Cash closing request conflict.");
            await transaction.CommitAsync(cancellationToken);
            return saved;
        }

        if (await closings.AnyAsync(row => row.BusinessDate == requested.BusinessDate, cancellationToken))
            throw new InvalidOperationException("The business day is already closed.");
        finalize(await CashPreviewAsync(gymId, requested.ClosedBy, membershipRevision, fromUtc, toUtc, cancellationToken));
        context.Set<CashClosing>().Add(requested);
        if (requested.CountedCashCents != requested.ExpectedCashCents)
        {
            var recipients = await NotificationRecipientsAsync(gymId, paymentVoided: false, cancellationToken);
            context.Set<InboxNotification>().AddRange(recipients.Select(accountId => new InboxNotification
            {
                GymId = gymId, AccountId = accountId, BusinessDate = requested.BusinessDate
            }));
        }
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return requested;
    }

    /// <summary>Finds eligible administrators who have not disabled this category under the gym lock.</summary>
    private Task<string[]> NotificationRecipientsAsync(int gymId, bool paymentVoided, CancellationToken cancellationToken) =>
        context.GymMemberships.Where(row => row.GymId == gymId && row.Role == AccountRole.GymAdmin && row.IsAccepted &&
            row.IsEnabled && !row.IsBlocked && !row.StudentAccessSuspended && !context.Set<NotificationPreference>().Any(preference =>
                preference.GymId == gymId && preference.AccountId == row.AccountId &&
                (paymentVoided ? !preference.PaymentVoided : !preference.CashClosingDiscrepancy)))
            .Select(row => row.AccountId).ToArrayAsync(cancellationToken);
}
