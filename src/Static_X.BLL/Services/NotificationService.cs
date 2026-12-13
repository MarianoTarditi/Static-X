using System.Globalization;
using BLL.DTOs.Accounts;
using BLL.Services.Interfaces;
using DAL.Repositories.Interfaces;
using Entity;

namespace BLL;

/// <summary>Validates inbox operations and maps persisted notices to public responses.</summary>
public sealed class NotificationService : INotificationService
{
    private const int PageSize = 20;
    private readonly INotificationRepository repository;
    private readonly TimeProvider time;

    /// <summary>Receives the scoped inbox repository and the application clock.</summary>
    public NotificationService(INotificationRepository repository, TimeProvider time)
    {
        this.repository = repository;
        this.time = time;
    }

    /// <summary>Returns a bounded inbox page with a cursor when more notices exist.</summary>
    public async Task<NotificationPageResponse> ReadAsync(int gymId, string actor, Guid revision, NotificationListRequest request,
        CancellationToken cancellationToken)
    {
        ValidateScope(gymId, actor, revision);
        ArgumentNullException.ThrowIfNull(request);
        if (request.BeforeId is <= 0) throw new ArgumentException("Invalid inbox cursor.", nameof(request));
        var (unreadCount, rows) = await repository.ReadAsync(gymId, actor, revision, request.UnreadOnly, request.BeforeId,
            PageSize + 1, cancellationToken);
        var items = rows.Take(PageSize).Select(MapNotice).ToArray();
        return new NotificationPageResponse(items, unreadCount, rows.Length > PageSize ? items[^1].Id : null);
    }

    /// <summary>Maps the persisted source of each confirmed event to the inbox contract.</summary>
    private static NotificationResponse MapNotice(InboxNotification row)
    {
        var id = row.Id.ToString(CultureInfo.InvariantCulture);
        if (row.CashClosing is { } cash)
            return new NotificationResponse(id, cash.BusinessDate, cash.ClosedAt, cash.CountedCashCents - cash.ExpectedCashCents, row.ReadAt);
        if (row.Payment is { VoidedAt: { } voidedAt } payment)
            return new NotificationResponse(id, PaymentCoveragePolicy.BusinessDate(voidedAt), voidedAt, 0, row.ReadAt, "paymentVoided", payment.AmountCents);
        if (row.ClassSession is { IsCancelled: true } session && row.ClassCancelledAt is { } cancelledAt && row.ReleasedBookings is { } released)
            return new NotificationResponse(id, PaymentCoveragePolicy.BusinessDate(cancelledAt), cancelledAt, 0, row.ReadAt, "classCancelled",
                className: session.Name, classStartsAt: session.StartsAt, releasedBookings: released);
        throw new InvalidOperationException("Inbox notice is missing its confirmed source.");
    }

    /// <summary>Returns category preferences, defaulting to enabled before the first save.</summary>
    public async Task<NotificationPreferencesResponse> ReadPreferencesAsync(int gymId, string actor, Guid revision, CancellationToken cancellationToken)
    {
        ValidateScope(gymId, actor, revision);
        var value = await repository.ReadPreferencesAsync(gymId, actor, revision, cancellationToken);
        return new NotificationPreferencesResponse(value?.CashClosingDiscrepancy ?? true, value?.PaymentVoided ?? true, value?.ClassCancelled ?? true);
    }

    /// <summary>Saves preferences for the selected membership while allowing older clients to omit the class category.</summary>
    public Task SavePreferencesAsync(int gymId, string actor, Guid revision, NotificationPreferencesRequest request, CancellationToken cancellationToken)
    {
        ValidateScope(gymId, actor, revision);
        ArgumentNullException.ThrowIfNull(request);
        if (request.CashClosingDiscrepancy is not { } cash || request.PaymentVoided is not { } voided)
            throw new ArgumentException("Both notification preferences are required.", nameof(request));
        return repository.SavePreferencesAsync(new NotificationPreference
        {
            GymId = gymId, AccountId = actor, CashClosingDiscrepancy = cash, PaymentVoided = voided
        }, revision, cancellationToken, request.ClassCancelled);
    }

    /// <summary>Marks one owned notice or, without an ID, all notices in the personal inbox.</summary>
    public Task<bool> MarkReadAsync(int gymId, string actor, Guid revision, long? id, CancellationToken cancellationToken)
    {
        ValidateScope(gymId, actor, revision);
        if (id is <= 0) throw new ArgumentOutOfRangeException(nameof(id));
        return repository.MarkReadAsync(gymId, actor, revision, id, time.GetUtcNow(), cancellationToken);
    }

    /// <summary>Rejects incomplete trusted membership scope before database access.</summary>
    private static void ValidateScope(int gymId, string actor, Guid revision)
    {
        if (gymId <= 0 || revision == Guid.Empty || string.IsNullOrWhiteSpace(actor) || actor.Length > 450 || actor.Any(char.IsControl))
            throw new UnauthorizedAccessException();
    }
}
