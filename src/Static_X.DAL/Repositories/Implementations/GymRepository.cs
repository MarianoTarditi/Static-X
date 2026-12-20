using DAL.Repositories.Interfaces;
using Entity;
using DAL.Repositories.Models;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Queries gyms and administrators and commits their accounting and lifecycle under the transactional mutex.</summary>
public sealed partial class GymRepository : IGymRepository
{
    private readonly StaticXDbContext context;

    /// <summary>Receives the persistence context for creation and administrative queries.</summary>
    public GymRepository(StaticXDbContext context)
    {
        this.context = context;
    }

    /// <summary>Reads the logo and verifies live selected authority in the same database query.</summary>
    public async Task<GymLogo?> ReadLogoAsync(int gymId, string actorId, Guid revision, CancellationToken cancellationToken)
    {
        var result = await (from gym in SelectedProfile(gymId, actorId, revision)
                            join logo in context.Set<GymLogo>() on gym.Id equals logo.GymId into logos
                            from logo in logos.DefaultIfEmpty()
                            select new { Logo = logo }).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (result is null) throw new UnauthorizedAccessException();
        return result.Logo;
    }

    /// <summary>Rechecks active authority inside the tenant mutex before atomically replacing or deleting the logo.</summary>
    public async Task WriteLogoAsync(int gymId, string actorId, Guid revision, GymLogo? replacement, CancellationToken cancellationToken)
    {
        if (replacement is not null && replacement.GymId != gymId)
            throw new ArgumentException("Logo does not match the selected gym.", nameof(replacement));

        await using var transaction = await context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
        if (await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken) != 1 ||
            !await SelectedProfile(gymId, actorId, revision).AnyAsync(cancellationToken))
            throw new UnauthorizedAccessException();

        var current = context.Set<GymLogo>().Where(logo => logo.GymId == gymId);
        if (replacement is null)
            await current.ExecuteDeleteAsync(cancellationToken);
        else if (await current.ExecuteUpdateAsync(setters => setters
            .SetProperty(logo => logo.MediaType, replacement.MediaType)
            .SetProperty(logo => logo.Content, replacement.Content), cancellationToken) == 0)
        {
            context.Set<GymLogo>().Add(replacement);
            await context.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>Reads an active gym only for the persisted administrator and selected revision.</summary>
    public async Task<Gym> ReadProfileAsync(int gymId, string actorId, Guid revision, CancellationToken cancellationToken) =>
        await SelectedProfile(gymId, actorId, revision).AsNoTracking().SingleOrDefaultAsync(cancellationToken)
        ?? throw new UnauthorizedAccessException();

    /// <summary>Revalidates the selected administrator under the tenant mutex and writes only profile columns.</summary>
    public async Task<Gym> WriteProfileAsync(int gymId, string actorId, Guid revision, Gym settings, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
        if (await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken) != 1)
            throw new UnauthorizedAccessException();

        var updated = await SelectedProfile(gymId, actorId, revision).ExecuteUpdateAsync(properties => properties
            .SetProperty(g => g.DisplayName, settings.DisplayName)
            .SetProperty(g => g.Address, settings.Address)
            .SetProperty(g => g.Phone, settings.Phone)
            .SetProperty(g => g.ContactEmail, settings.ContactEmail), cancellationToken);
        if (updated != 1) throw new UnauthorizedAccessException();

        var result = await ReadProfileAsync(gymId, actorId, revision, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    /// <summary>Scopes a profile operation to a live administrator membership and active gym.</summary>
    private IQueryable<Gym> SelectedProfile(int gymId, string actorId, Guid revision) =>
        context.Gimnasios.Where(gym => gym.Id == gymId && gym.IsEnabled &&
            context.GymMemberships.Any(membership => membership.GymId == gym.Id && membership.AccountId == actorId &&
                membership.Revision == revision && membership.Role == AccountRole.GymAdmin && membership.IsAccepted &&
                membership.IsEnabled && !membership.IsBlocked && !membership.StudentAccessSuspended) &&
            context.Users.Any(person => person.Id == actorId && person.IsEnabled && person.EmailConfirmed));

    /// <summary>Checks persisted global authority without inferring it from legacy roles or gyms.</summary>
    private async Task RequirePlatformAsync(string actorId, CancellationToken ct)
    {
        if (!await context.Users.AsNoTracking().AnyAsync(u => u.Id == actorId && u.IsPlatformAdministrator &&
            u.IsEnabled && u.EmailConfirmed, ct)) throw new UnauthorizedAccessException();
    }

    /// <summary>Projects only public identity and membership state for all gym administrators.</summary>
    public async Task<GymAdministratorPage?> ListAdministratorsAsync(int gymId, string actorId, int offset, int pageSize, CancellationToken cancellationToken)
    {
        await RequirePlatformAsync(actorId, cancellationToken);
        if (!await context.Gimnasios.AsNoTracking().AnyAsync(g => g.Id == gymId, cancellationToken)) return null;
        var query = from membership in context.GymMemberships.AsNoTracking()
                    join user in context.Users.AsNoTracking() on membership.AccountId equals user.Id
                    where membership.GymId == gymId && membership.Role == AccountRole.GymAdmin
                    select new { user.Id, user.Email, user.EmailConfirmed, membership.IsAccepted, membership.IsEnabled, membership.IsBlocked };
        var count = await query.CountAsync(cancellationToken);
        var items = await query.OrderBy(a => a.Id).Skip(offset).Take(pageSize).ToArrayAsync(cancellationToken);
        return new GymAdministratorPage(items.Select(a => new GymAdministratorProjection(a.Id, gymId, a.Email!,
            a.EmailConfirmed, a.IsAccepted, a.IsEnabled, a.IsBlocked)).ToArray(), count);
    }

    /// <summary>Reads financial state separately from student payments for a valid global operator.</summary>
    public async Task<GymSubscriptionSnapshot?> ReadSubscriptionAsync(int gymId, string actorId, int offset, int pageSize, int paymentYear, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
        await RequirePlatformAsync(actorId, cancellationToken);
        var snapshot = await LoadSubscriptionAsync(gymId, false, offset, pageSize, null, cancellationToken, paymentYear);
        await transaction.CommitAsync(cancellationToken);
        return snapshot;
    }

    /// <summary>Loads the gym, its state and financial facts without inferring admitted administrators.</summary>
    private async Task<GymSubscriptionSnapshot?> LoadSubscriptionAsync(int gymId, bool tracking, int offset, int pageSize, Guid? requestKey, CancellationToken ct,
        int? paymentYear = null)
    {
        var gyms = tracking ? context.Gimnasios : context.Gimnasios.AsNoTracking();
        var gym = await gyms.SingleOrDefaultAsync(g => g.Id == gymId, ct);
        if (gym is null) return null;
        var states = tracking ? context.Set<GymSubscription>() : context.Set<GymSubscription>().AsNoTracking();
        var state = await states.SingleOrDefaultAsync(s => s.GymId == gymId, ct) ?? new GymSubscription { GymId = gymId };
        var facts = context.Set<GymSubscriptionEntry>().AsNoTracking().Where(e => e.GymId == gymId);
        var chargeTotal = await facts.Where(e => e.Kind == "Charge").SumAsync(e => (long?)e.AmountCents, ct) ?? 0;
        var paymentTotal = await facts.Where(e => e.Kind == "Payment").SumAsync(e => (long?)e.AmountCents, ct) ?? 0;
        var count = await facts.CountAsync(ct);
        var lastRecorded = await facts.MaxAsync(e => (DateTime?)e.RecordedAtUtc, ct);
        var selected = requestKey.HasValue ? facts.Where(e => e.RequestKey == requestKey) : facts;
        var entries = await selected.OrderByDescending(e => e.RecordedAtUtc).ThenByDescending(e => e.PeriodSequence).ThenByDescending(e => e.Id)
            .Skip(offset).Take(pageSize).ToArrayAsync(ct);
        long annualPaymentCents = 0;
        int annualPaymentCount = 0;
        if (paymentYear is { } year)
        {
            var start = new DateTime(year, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var payments = facts.Where(e => e.Kind == "Payment" && e.RecordedAtUtc >= start);
            if (year < DateTime.MaxValue.Year)
            {
                var end = start.AddYears(1);
                payments = payments.Where(e => e.RecordedAtUtc < end);
            }
            var annual = await payments.GroupBy(_ => 1).Select(group => new
            {
                AmountCents = group.Sum(e => e.AmountCents),
                Count = group.Count()
            }).SingleOrDefaultAsync(ct);
            annualPaymentCents = annual?.AmountCents ?? 0;
            annualPaymentCount = annual?.Count ?? 0;
        }
        string? suspensionActorId = null;
        if (!tracking && state.SuspendedAtUtc is { } suspendedAt)
        {
            var actors = await facts.Where(e => e.Kind == "Suspend" && e.RecordedAtUtc == suspendedAt)
                .Select(e => e.ActorId).Distinct().Take(2).ToArrayAsync(ct);
            if (actors.Length == 1) suspensionActorId = actors[0];
        }
        var admitted = await context.GymMemberships.AsNoTracking().AnyAsync(m => m.GymId == gymId &&
            m.Role == AccountRole.GymAdmin && m.IsAccepted && m.IsEnabled && !m.IsBlocked && !m.StudentAccessSuspended &&
            context.Users.Any(u => u.Id == m.AccountId && u.IsEnabled && u.EmailConfirmed && u.PasswordHash != null), ct);
        return new GymSubscriptionSnapshot(gym, state, entries, admitted, chargeTotal, paymentTotal, count, lastRecorded, suspensionActorId,
            annualPaymentCents, annualPaymentCount);
    }

    /// <summary>Calculates and commits facts under the gym mutex while revoking only its memberships.</summary>
    public async Task<GymSubscriptionEntry?> CommitSubscriptionAsync(int gymId, string actorId, Guid requestKey,
        Func<GymSubscriptionSnapshot, GymSubscriptionCommit> calculate, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
        try
        {
            await RequirePlatformAsync(actorId, cancellationToken);
            if (await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken) != 1) return null;
            foreach (var tracked in context.ChangeTracker.Entries().Where(e =>
                e.Entity is Gym gym && gym.Id == gymId || e.Entity is GymSubscription state && state.GymId == gymId ||
                e.Entity is GymMembership membership && membership.GymId == gymId).ToArray())
                await tracked.ReloadAsync(cancellationToken);
            var snapshot = await LoadSubscriptionAsync(gymId, true, 0, 1, requestKey, cancellationToken);
            if (snapshot is null) return null;
            var plan = calculate(snapshot);
            if (plan.Entries.Count != 0)
            {
                if (context.Entry(snapshot.Subscription).State == EntityState.Detached)
                    context.Add(snapshot.Subscription);
                snapshot.Subscription.Revision = Guid.NewGuid();
                context.AddRange(plan.Entries);
                if (plan.RevokeMemberships)
                {
                    var memberships = await context.GymMemberships.Where(m => m.GymId == gymId).ToArrayAsync(cancellationToken);
                    foreach (var membership in memberships) membership.Revision = Guid.NewGuid();
                }
                await context.SaveChangesAsync(cancellationToken);
            }
            await transaction.CommitAsync(cancellationToken);
            return plan.Result;
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            context.ChangeTracker.Clear();
            throw;
        }
    }

    /// <summary>Adds the gym to the context, saves changes and returns the persisted entity.</summary>
    public async Task<Gym> AddAsync(Gym gym, CancellationToken cancellationToken)
    {
        await context.Gimnasios.AddAsync(gym, cancellationToken);
        await context.SaveChangesAsync(cancellationToken);
        return gym;
    }

    /// <summary>Counts all gyms and retrieves an untracked page ordered by identifier.</summary>
    public Task<GymPage> ListAsync(int offset, int pageSize, CancellationToken cancellationToken) =>
        ListSortedAsync(offset, pageSize, GymListSort.Id, false, cancellationToken);

    /// <summary>Queries one gym page ordered by a whitelisted key joined to its optional subscription state, with Id as tiebreaker.</summary>
    public async Task<GymPage> ListSortedAsync(int offset, int pageSize, GymListSort sort, bool descending, CancellationToken cancellationToken)
    {
        var gyms = context.Gimnasios.AsNoTracking();
        var count = await gyms.CountAsync(cancellationToken);
        var rows = from gym in gyms
                   join state in context.Set<GymSubscription>().AsNoTracking() on gym.Id equals state.GymId into states
                   from state in states.DefaultIfEmpty()
                   select new
                   {
                       Gym = gym,
                       Status = state == null || state.StartedAtUtc == null ? 1 : state.SuspendedAtUtc != null ? 2 : 0,
                       Price = state == null ? 0L : state.MonthlyPriceCents,
                   };
        var ordered = sort switch
        {
            GymListSort.Name => descending ? rows.OrderByDescending(r => r.Gym.Name) : rows.OrderBy(r => r.Gym.Name),
            GymListSort.Status => descending ? rows.OrderByDescending(r => r.Status) : rows.OrderBy(r => r.Status),
            GymListSort.Price => descending ? rows.OrderByDescending(r => r.Price) : rows.OrderBy(r => r.Price),
            GymListSort.Id => descending ? rows.OrderByDescending(r => r.Gym.Id) : rows.OrderBy(r => r.Gym.Id),
            _ => throw new ArgumentOutOfRangeException(nameof(sort)),
        };
        if (sort != GymListSort.Id) ordered = ordered.ThenBy(r => r.Gym.Id);
        var items = await ordered.Skip(offset).Take(pageSize).Select(r => r.Gym).ToArrayAsync(cancellationToken);
        return new GymPage(items, count);
    }

    /// <summary>Queries administrators eligible for reissue and distinguishes a missing gym from an empty page.</summary>
    public async Task<PendingAdministratorPage?> ListPendingAdministratorsAsync(int gymId, int offset, int pageSize,
        CancellationToken cancellationToken)
    {
        if (!await context.Gimnasios.AsNoTracking().AnyAsync(g => g.Id == gymId, cancellationToken))
            return null;
        var pending = context.Users.AsNoTracking().Where(u => u.IsEnabled &&
            (!u.EmailConfirmed && u.PasswordHash == null || u.EmailConfirmed && u.PasswordHash != null &&
                context.ActivationInvitations.Any(i => i.AccountId == u.Id && i.GymId == gymId && i.ExpectedRole == AccountRole.GymAdmin && i.RequiresOwnershipAcceptance)) &&
            context.GymMemberships.Any(m => m.AccountId == u.Id && m.GymId == gymId && m.Role == AccountRole.GymAdmin &&
                !m.IsAccepted && !m.IsEnabled && !m.IsBlocked && !m.StudentAccessSuspended) &&
            context.ProvisioningRequests.Any(r => r.GymId == gymId && r.InitialAdminAccountId == u.Id));
        var count = await pending.CountAsync(cancellationToken);
        var items = await pending.OrderBy(u => u.Id).Skip(offset).Take(pageSize)
            .Select(u => new Account(u.Id, gymId, u.Email!, AccountRole.GymAdmin)).ToArrayAsync(cancellationToken);
        return new PendingAdministratorPage(items, count);
    }
}
