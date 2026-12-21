using DAL.Repositories.Interfaces;
using DAL.Repositories.Models;
using Entity;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Persists gym-isolated prices and payments with revisions and transactional exclusion.</summary>
public sealed partial class PaymentRepository : IPaymentRepository
{
    private readonly StaticXDbContext context;
    private readonly IHttpContextAccessor? http;

    /// <summary>Receives the persistence context for the current scope and the request whose client is audited.</summary>
    public PaymentRepository(StaticXDbContext context, IHttpContextAccessor? http = null)
    {
        this.context = context;
        this.http = http;
    }

    /// <summary>Composes live same-gym administrator authority tied to the exact selected membership revision.</summary>
    private IQueryable<int> AuthorizedRecentGymQuery(int gymId, string actorId, Guid membershipRevision) =>
        from membership in context.GymMemberships
        join gym in context.Gimnasios on membership.GymId equals gym.Id
        where gym.Id == gymId && gym.IsEnabled && membership.AccountId == actorId &&
            membership.Role == AccountRole.GymAdmin && membership.Revision == membershipRevision &&
            membership.IsAccepted && membership.IsEnabled && !membership.IsBlocked && !membership.StudentAccessSuspended
        select gym.Id;

    /// <summary>Counts and pages today's registrations in SQL while guarding every read with live selected authority.</summary>
    public async Task<RecentPaymentPage> RecentAsync(int gymId, string actorId, Guid membershipRevision, DateTimeOffset fromUtc,
        DateTimeOffset toUtc, int skip, int take, CancellationToken cancellationToken)
    {
        if (gymId <= 0 || string.IsNullOrWhiteSpace(actorId) || actorId.Length > 450 || membershipRevision == Guid.Empty)
            throw new UnauthorizedAccessException();
        if (fromUtc >= toUtc || skip < 0 || take is < 1 or > 100) throw new ArgumentException("Invalid recent payment query.");

        var authority = AuthorizedRecentGymQuery(gymId, actorId, membershipRevision);
        var entries = context.Payments.AsNoTracking()
            .Where(payment => payment.GymId == gymId && payment.CreatedAt >= fromUtc && payment.CreatedAt < toUtc);
        var rows = from payment in entries
                   join student in context.Alumnos.AsNoTracking()
                       on new { payment.GymId, payment.StudentId } equals new { student.GymId, StudentId = student.Id }
                   select new { Payment = payment, StudentName = student.FirstName + " " + student.LastName };

        // A nullable outer authority row distinguishes an authorized empty day from revoked authority.
        var count = await authority.Select(id => (int?)rows.Count()).SingleOrDefaultAsync(cancellationToken)
            ?? throw new UnauthorizedAccessException();
        var page = await rows.Where(row => authority.Any())
            .OrderByDescending(row => row.Payment.CreatedAt).ThenByDescending(row => row.Payment.Id).Skip(skip).Take(take)
            .Select(row => new RecentPaymentProjection(row.Payment.Id, row.Payment.StudentId, row.StudentName,
                row.Payment.AmountCents, row.Payment.Method, row.Payment.PaidOn, row.Payment.CreatedAt, row.Payment.VoidedAt != null,
                context.Users.Where(person => person.Id == row.Payment.ActorId && person.EmailConfirmed &&
                    person.UserName != null && person.UserName != "" &&
                    context.GymMemberships.Any(membership => membership.GymId == gymId && membership.AccountId == person.Id &&
                        (membership.Role == AccountRole.GymAdmin || membership.Role == AccountRole.Trainer) &&
                        membership.IsAccepted && membership.IsEnabled && !membership.IsBlocked && !membership.StudentAccessSuspended))
                    .Select(person => person.UserName).FirstOrDefault()))
            .ToArrayAsync(cancellationToken);

        // Recheck even for an empty or out-of-range page; count and page are not a transaction snapshot.
        if (!await authority.AnyAsync(cancellationToken)) throw new UnauthorizedAccessException();
        return new RecentPaymentPage(page, count);
    }

    /// <summary>Composes active record coverage aggregates using the latest nonvoid payment by sequence.</summary>
    private IQueryable<PaymentSummary> CoverageSummaryQuery(int gymId, DateOnly today, DateOnly soonEnd)
    {
        var latest = context.Payments.Where(p => p.GymId == gymId && p.VoidedAt == null &&
            !context.Payments.Any(next => next.GymId == gymId && next.StudentId == p.StudentId && next.VoidedAt == null && next.Sequence > p.Sequence));
        var rows = from student in context.Alumnos
                   where student.GymId == gymId && student.IsActive
                   join payment in latest on student.Id equals payment.StudentId into payments
                   from payment in payments.DefaultIfEmpty()
                   select new { End = (DateOnly?)payment.CoverageEndExclusive };
        return rows.GroupBy(r => 1).Select(group => new PaymentSummary
        {
            ActiveStudents = group.Count(),
            NoValidPayment = group.Sum(r => r.End == null ? 1 : 0),
            Expired = group.Sum(r => r.End <= today ? 1 : 0),
            DueSoon = group.Sum(r => r.End > today && r.End <= soonEnd ? 1 : 0),
            Current = group.Sum(r => r.End > soonEnd ? 1 : 0)
        });
    }

    /// <summary>Aggregates one renewal per remaining active coverage in the month and selects its effective price.</summary>
    private IQueryable<PaymentSummary> RenewalSummaryQuery(int gymId, DateOnly today, DateOnly nextMonth)
    {
        var rows = context.Payments.Where(p => p.GymId == gymId && p.VoidedAt == null &&
            p.CoverageStart <= today && p.CoverageEndExclusive > today && p.CoverageEndExclusive < nextMonth &&
            context.Alumnos.Any(s => s.GymId == gymId && s.Id == p.StudentId && s.IsActive) &&
            !context.Payments.Any(next => next.GymId == gymId && next.StudentId == p.StudentId && next.VoidedAt == null && next.Sequence > p.Sequence))
            .Select(p => new { End = p.CoverageEndExclusive }).Select(renewal => new
            {
                Amount = context.GymPassPrices.Where(price => price.GymId == gymId &&
                        price.EffectiveFrom <= renewal.End)
                    .OrderByDescending(price => price.EffectiveFrom).Select(price => (long?)price.AmountCents).FirstOrDefault()
            });
        return rows.GroupBy(r => 1).Select(group => new PaymentSummary
        {
            RenewalCount = group.Count(),
            RenewalCents = group.Sum(r => r.Amount == null ? 1 : 0) > 0 ? null : group.Sum(r => r.Amount)
        });
    }

    /// <summary>Executes independent aggregates without loading records or guaranteeing a cross-query snapshot.</summary>
    public async Task<PaymentSummary> SummaryAsync(int gymId, DateOnly today, DateOnly soonEnd, DateOnly nextMonth, CancellationToken cancellationToken)
    {
        var result = await CoverageSummaryQuery(gymId, today, soonEnd).SingleOrDefaultAsync(cancellationToken) ?? new PaymentSummary();
        var renewal = await RenewalSummaryQuery(gymId, today, nextMonth).SingleOrDefaultAsync(cancellationToken);
        result.RenewalCount = renewal?.RenewalCount ?? 0;
        result.RenewalCents = renewal is not null ? renewal.RenewalCents :
            await context.GymPassPrices.AnyAsync(p => p.GymId == gymId && p.EffectiveFrom <= today, cancellationToken) ? 0L : null;
        return result;
    }

    /// <summary>Groups original amounts by payment method and void state within inclusive payment dates.</summary>
    private IQueryable<PaymentCollection> CollectionsQuery(int gymId, DateOnly from, DateOnly to) =>
        context.Payments.Where(p => p.GymId == gymId && p.PaidOn >= from && p.PaidOn <= to)
            .GroupBy(p => p.Method).Select(group => new PaymentCollection
            {
                Method = group.Key,
                ValidCount = group.Sum(p => p.VoidedAt == null ? 1 : 0),
                ValidCents = group.Sum(p => p.VoidedAt == null ? p.AmountCents : 0L),
                VoidCount = group.Sum(p => p.VoidedAt != null ? 1 : 0),
                VoidCents = group.Sum(p => p.VoidedAt != null ? p.AmountCents : 0L)
            });

    /// <summary>Materializes only payment method aggregates without excluding inactive records from history.</summary>
    public async Task<IReadOnlyList<PaymentCollection>> CollectionsAsync(int gymId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await CollectionsQuery(gymId, from, to).ToArrayAsync(cancellationToken);

    /// <summary>Aggregates a bounded pair of receipt-date periods with live selected authority in the same query.</summary>
    public async Task<IReadOnlyList<PaymentCollectionDay>> CollectionDaysAsync(int gymId, string actorId, Guid membershipRevision,
        DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        if (from > to || to.DayNumber - from.DayNumber >= 732)
            throw new ArgumentException("Invalid collections reporting window.");

        var daily = context.Payments.Where(payment => payment.GymId == gymId && payment.PaidOn >= from && payment.PaidOn <= to)
            .GroupBy(payment => new { payment.GymId, payment.PaidOn, payment.Method })
            .Select(group => new
            {
                group.Key.GymId, group.Key.PaidOn, group.Key.Method,
                ValidCount = group.Sum(payment => payment.VoidedAt == null ? 1 : 0),
                ValidCents = group.Sum(payment => payment.VoidedAt == null ? payment.AmountCents : 0L),
                VoidCount = group.Sum(payment => payment.VoidedAt != null ? 1 : 0),
                VoidCents = group.Sum(payment => payment.VoidedAt != null ? payment.AmountCents : 0L)
            });
        var rows = await (
            from authorizedGym in AuthorizedRecentGymQuery(gymId, actorId, membershipRevision)
            join day in daily on authorizedGym equals day.GymId into days
            from day in days.DefaultIfEmpty()
            select new
            {
                PaidOn = (DateOnly?)day.PaidOn, Method = (PaymentMethod?)day.Method,
                ValidCount = (int?)day.ValidCount, ValidCents = (long?)day.ValidCents,
                VoidCount = (int?)day.VoidCount, VoidCents = (long?)day.VoidCents
            }).ToArrayAsync(cancellationToken);
        if (rows.Length == 0) throw new UnauthorizedAccessException();

        return rows.Where(row => row.PaidOn.HasValue && row.Method != null)
            .Select(row => new PaymentCollectionDay(row.PaidOn!.Value, row.Method!, row.ValidCount ?? 0,
                row.ValidCents ?? 0, row.VoidCount ?? 0, row.VoidCents ?? 0)).ToArray();
    }

    /// <summary>Counts and pages the same filtered gym ledger joined to current names, including inactive records.</summary>
    public async Task<PaymentTransactionPage> TransactionsAsync(int gymId, DateOnly from, DateOnly to, PaymentMethod? method,
        bool? isVoid, string? studentName, long? paymentId, PaymentTransactionSort sort, bool descending, int skip, int take,
        CancellationToken cancellationToken)
    {
        var entries = context.Payments.AsNoTracking().Where(p => p.GymId == gymId && p.PaidOn >= from && p.PaidOn <= to);
        if (method is { } selectedMethod) entries = entries.Where(p => p.Method == selectedMethod);
        if (isVoid is { } selectedVoidState) entries = entries.Where(p => (p.VoidedAt != null) == selectedVoidState);
        if (paymentId is { } selectedId) entries = entries.Where(p => p.Id == selectedId);

        var rows = from payment in entries
                   join student in context.Alumnos.AsNoTracking()
                       on new { payment.GymId, payment.StudentId } equals new { student.GymId, StudentId = student.Id }
                   select new { Payment = payment, StudentName = student.FirstName + " " + student.LastName };
        if (studentName is not null) rows = rows.Where(r => r.StudentName.Contains(studentName));

        var totals = await rows.GroupBy(r => r.Payment.VoidedAt != null)
            .Select(g => new { IsVoid = g.Key, Count = g.Count(), Cents = g.Sum(r => r.Payment.AmountCents) })
            .ToArrayAsync(cancellationToken);
        var valid = totals.FirstOrDefault(t => !t.IsVoid);
        var voided = totals.FirstOrDefault(t => t.IsVoid);
        var count = (valid?.Count ?? 0) + (voided?.Count ?? 0);

        var ordered = sort switch
        {
            var item when item == PaymentTransactionSort.Student => descending ? rows.OrderByDescending(r => r.StudentName) : rows.OrderBy(r => r.StudentName),
            var item when item == PaymentTransactionSort.Method => descending ? rows.OrderByDescending(r => r.Payment.Method) : rows.OrderBy(r => r.Payment.Method),
            var item when item == PaymentTransactionSort.Amount => descending ? rows.OrderByDescending(r => r.Payment.AmountCents) : rows.OrderBy(r => r.Payment.AmountCents),
            // Identity order is registration order and avoids provider-specific DateTimeOffset ordering.
            var item when item == PaymentTransactionSort.RegisteredAt || item == PaymentTransactionSort.Receipt =>
                descending ? rows.OrderByDescending(r => r.Payment.Id) : rows.OrderBy(r => r.Payment.Id),
            _ => descending ? rows.OrderByDescending(r => r.Payment.PaidOn) : rows.OrderBy(r => r.Payment.PaidOn),
        };
        // Receipt id breaks ties so pages stay deterministic.
        ordered = descending ? ordered.ThenByDescending(r => r.Payment.Id) : ordered.ThenBy(r => r.Payment.Id);
        var page = await ordered.Skip(skip).Take(take)
            .Select(r => new PaymentTransactionProjection(r.Payment.Id, r.Payment.StudentId, r.StudentName, r.Payment.PaidOn,
                r.Payment.CreatedAt, r.Payment.Method, r.Payment.AmountCents, r.Payment.VoidedAt != null))
            .ToArrayAsync(cancellationToken);
        return new PaymentTransactionPage(page, count, valid?.Count ?? 0, valid?.Cents ?? 0, voided?.Count ?? 0, voided?.Cents ?? 0);
    }

    /// <summary>Reads payment terms using the single general gym tariff effective at paid-on.</summary>
    public async Task<PaymentSnapshot?> SnapshotAsync(int gymId, int studentId, DateOnly paidOn, CancellationToken cancellationToken)
    {
        var ficha = await (from student in context.Alumnos.AsNoTracking()
                           join gym in context.Gimnasios on student.GymId equals gym.Id
                           where student.GymId == gymId && student.Id == studentId && student.DeletedAt == null
                           select student)
            .SingleOrDefaultAsync(cancellationToken);
        if (ficha is null) return null;
        var last = await context.Payments.AsNoTracking().Where(p => p.GymId == gymId && p.StudentId == studentId && p.VoidedAt == null)
            .OrderByDescending(p => p.Sequence).FirstOrDefaultAsync(cancellationToken);
        var price = await context.GymPassPrices.AsNoTracking().Where(p => p.GymId == gymId && p.EffectiveFrom <= paidOn)
            .OrderByDescending(p => p.EffectiveFrom).FirstOrDefaultAsync(cancellationToken);
        return new PaymentSnapshot(ficha, last, price);
    }

    /// <summary>Finds only the explicit link between an account and student record in the same gym.</summary>
    public Task<Student?> FindOwnAsync(int gymId, string accountId, CancellationToken cancellationToken) =>
        context.Alumnos.AsNoTracking().SingleOrDefaultAsync(s => s.GymId == gymId && s.AccountId == accountId &&
            context.GymMemberships.Any(m => m.GymId == gymId && m.AccountId == accountId && m.Role == AccountRole.Student &&
                m.IsAccepted && m.IsEnabled && !m.IsBlocked && !m.StudentAccessSuspended), cancellationToken);

    /// <summary>Finds the original result of an idempotency key even after the payment is voided.</summary>
    public Task<Payment?> FindReplayAsync(int gymId, string key, CancellationToken cancellationToken) =>
        context.Payments.AsNoTracking().SingleOrDefaultAsync(p => p.GymId == gymId && p.IdempotencyKey == key, cancellationToken);

    /// <summary>Inserts an immutable price while preventing duplicate effective dates under the gym mutex.</summary>
    public async Task<GymPassPrice> SetPriceAsync(GymPassPrice price, bool initial, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        if (await TenantAccountLock.AcquireAsync(context, price.GymId, cancellationToken) != 1) throw new KeyNotFoundException();
        if (price.AmountCents is <= 0 or > 10000000000 || string.IsNullOrWhiteSpace(price.CreatedBy)) throw new ArgumentException("Invalid general price.");
        var generalPrices = context.GymPassPrices.Where(p => p.GymId == price.GymId);
        var exists = await generalPrices.AnyAsync(cancellationToken);
        if (initial == exists || await generalPrices.AnyAsync(p => p.EffectiveFrom == price.EffectiveFrom, cancellationToken))
            throw new InvalidOperationException("A price already exists for that effective date. Retry on the next business day.");
        var previous = await generalPrices.AsNoTracking().OrderByDescending(p => p.EffectiveFrom).FirstOrDefaultAsync(cancellationToken);
        context.GymPassPrices.Add(price);
        await context.SaveChangesAsync(cancellationToken);
        var audit = await NewAuditAsync(price.GymId, PaymentAuditEvent.PriceChanged, price.CreatedBy, price.CreatedAt, cancellationToken);
        audit.AmountCents = price.AmountCents;
        audit.Before = previous is null ? null : PriceSnapshot(previous);
        audit.After = PriceSnapshot(price);
        context.PaymentAuditEntries.Add(audit);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return price;
    }

    /// <summary>Records a single extension conditioned on the observed revision, price and active student record.</summary>
    public async Task<Payment> RegisterAsync(Payment payment, long revision, DateOnly today, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        if (await TenantAccountLock.AcquireAsync(context, payment.GymId, cancellationToken) != 1) throw new KeyNotFoundException();
        var replay = await FindReplayAsync(payment.GymId, payment.IdempotencyKey, cancellationToken);
        if (replay is not null)
        {
            if (replay.RequestFingerprint != payment.RequestFingerprint || replay.ActorId != payment.ActorId ||
                replay.StudentId != payment.StudentId || replay.PaidOn != payment.PaidOn || replay.Method != payment.Method)
                throw new InvalidOperationException("Idempotency conflict.");
            return replay;
        }
        var snapshot = await SnapshotAsync(payment.GymId, payment.StudentId, payment.PaidOn, cancellationToken);
        if (snapshot is null || !snapshot.Student.IsActive || snapshot.Student.PaymentRevision != revision ||
             snapshot.Price is null || snapshot.Price.Id != payment.PriceId || snapshot.Price.AmountCents != payment.AmountCents ||
             payment.EnrollmentFeeCents != 0 || payment.CashDiscountCents != 0 ||
            snapshot.LastPayment?.Id != payment.PreviousPaymentId || payment.PaidOn > today ||
            (snapshot.LastPayment is not null && payment.PaidOn < snapshot.LastPayment.PaidOn) ||
            payment.Method is null || payment.Sequence != revision + 1 ||
            payment.CoverageEndExclusive != payment.ExtensionStart.AddDays(30) ||
            payment.ExtensionStart != (snapshot.LastPayment is not null && snapshot.LastPayment.CoverageEndExclusive > payment.PaidOn ? snapshot.LastPayment.CoverageEndExclusive : payment.PaidOn) ||
            payment.CoverageStart != (snapshot.LastPayment is not null && snapshot.LastPayment.CoverageEndExclusive >= payment.PaidOn ? snapshot.LastPayment.CoverageStart : payment.PaidOn) ||
            string.IsNullOrWhiteSpace(payment.ActorId) || payment.IdempotencyKey.Length is < 1 or > 128 || payment.RequestFingerprint.Length != 64)
            throw new InvalidOperationException("Payment state changed. Request a new preview.");
        var changed = await context.Alumnos.Where(s => s.GymId == payment.GymId && s.Id == payment.StudentId && s.IsActive && s.PaymentRevision == revision)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.PaymentRevision, revision + 1), cancellationToken);
        if (changed != 1) throw new InvalidOperationException("Payment state changed.");
        context.Payments.Add(payment);
        await context.SaveChangesAsync(cancellationToken);
        var audit = await NewAuditAsync(payment.GymId, PaymentAuditEvent.PaymentRegistered, payment.ActorId, payment.CreatedAt, cancellationToken);
        await WithStudentAsync(audit, payment.StudentId, cancellationToken);
        audit.PaymentId = payment.Id;
        audit.AmountCents = payment.AmountCents;
        audit.Method = payment.Method;
        audit.PaidUntilBefore = snapshot.LastPayment?.CoverageEndExclusive;
        audit.PaidUntilAfter = payment.CoverageEndExclusive;
        audit.Before = snapshot.LastPayment is null ? null : PaymentSnapshot(snapshot.LastPayment);
        audit.After = PaymentSnapshot(payment);
        context.PaymentAuditEntries.Add(audit);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return payment;
    }

    /// <summary>Voids only the latest nonvoid payment of the student, returning false when the payment is not theirs.</summary>
    public async Task<bool> VoidAsync(int gymId, int studentId, long paymentId, string actorId, string reason, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        if (await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken) != 1) return false;
        // A payment outside this gym and student is reported as absent, never as a conflict, so its existence is not revealed.
        if (!await context.Payments.AnyAsync(p => p.GymId == gymId && p.StudentId == studentId && p.Id == paymentId, cancellationToken)) return false;
        var last = await context.Payments.AsNoTracking().Where(p => p.GymId == gymId && p.StudentId == studentId && p.VoidedAt == null)
            .OrderByDescending(p => p.Sequence).FirstOrDefaultAsync(cancellationToken);
        if (last?.Id != paymentId) throw new InvalidOperationException("Only the last nonvoid payment can be voided.");
        if (string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(reason) || reason.Length > 500) throw new ArgumentException("Invalid void audit.");
        if (await context.Payments.Where(p => p.GymId == gymId && p.StudentId == studentId && p.Id == paymentId && p.VoidedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.VoidedAt, now).SetProperty(p => p.VoidedBy, actorId).SetProperty(p => p.VoidReason, reason), cancellationToken) != 1)
            throw new InvalidOperationException("Payment state changed.");
        await context.Alumnos.Where(s => s.GymId == gymId && s.Id == studentId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.PaymentRevision, x => x.PaymentRevision + 1), cancellationToken);
        var restored = await context.Payments.AsNoTracking().Where(p => p.GymId == gymId && p.StudentId == studentId && p.VoidedAt == null)
            .OrderByDescending(p => p.Sequence).FirstOrDefaultAsync(cancellationToken);
        var audit = await NewAuditAsync(gymId, PaymentAuditEvent.PaymentVoided, actorId, now, cancellationToken);
        await WithStudentAsync(audit, studentId, cancellationToken);
        audit.PaymentId = last.Id;
        audit.AmountCents = last.AmountCents;
        audit.Method = last.Method;
        audit.PaidUntilBefore = last.CoverageEndExclusive;
        audit.PaidUntilAfter = restored?.CoverageEndExclusive;
        audit.Detail = reason;
        audit.Before = PaymentSnapshot(last);
        last.VoidedAt = now;
        last.VoidedBy = actorId;
        last.VoidReason = reason;
        audit.After = PaymentSnapshot(last);
        context.PaymentAuditEntries.Add(audit);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Gets gym price history without entity tracking.</summary>
    public async Task<IReadOnlyList<GymPassPrice>> PricesAsync(int gymId, CancellationToken cancellationToken) =>
        await context.GymPassPrices.AsNoTracking().Where(p => p.GymId == gymId).OrderBy(p => p.EffectiveFrom).ToArrayAsync(cancellationToken);

    /// <summary>Gets a deterministic page of the student's complete payment history.</summary>
    public async Task<IReadOnlyList<Payment>> HistoryAsync(int gymId, int studentId, int skip, int take, CancellationToken cancellationToken) =>
        await context.Payments.AsNoTracking().Where(p => p.GymId == gymId && p.StudentId == studentId)
            .OrderByDescending(p => p.Sequence).Skip(skip).Take(take).ToArrayAsync(cancellationToken);

    /// <summary>Counts the student's complete payment history, voided payments included.</summary>
    public Task<int> HistoryCountAsync(int gymId, int studentId, CancellationToken cancellationToken) =>
        context.Payments.AsNoTracking().CountAsync(p => p.GymId == gymId && p.StudentId == studentId, cancellationToken);

    /// <summary>Projects only the name fields of the requested persons, never credentials.</summary>
    public async Task<IReadOnlyList<IdentityAccount>> PersonNamesAsync(IReadOnlyCollection<string> personIds, CancellationToken cancellationToken)
    {
        if (personIds.Count == 0) return Array.Empty<IdentityAccount>();
        return await context.Users.AsNoTracking().Where(person => personIds.Contains(person.Id))
            .Select(person => new IdentityAccount { Id = person.Id, FirstName = person.FirstName, LastName = person.LastName,
                Email = person.Email })
            .ToArrayAsync(cancellationToken);
    }

    /// <summary>Projects and pages records with their latest payment and filters activity and coverage without per-row queries.</summary>
    public async Task<PaymentStudentPage> ListAsync(int gymId, string? search, PaymentStatus? status, bool? active, DateOnly today, int skip, int take, CancellationToken cancellationToken)
    {
        var query = context.Alumnos.AsNoTracking().Where(s => s.GymId == gymId && s.DeletedAt == null);
        if (active.HasValue) query = query.Where(s => s.IsActive == active.Value);
        if (search is not null) query = query.Where(s => (s.FirstName + " " + s.LastName).Contains(search));
        var rows = query.Select(s => new
        {
            Student = s,
            Last = context.Payments.Where(p => p.GymId == gymId && p.StudentId == s.Id && p.VoidedAt == null).OrderByDescending(p => p.Sequence).FirstOrDefault()
        });
        var soonEnd = today.AddDays(8);
        if (status == PaymentStatus.NoPayments) rows = rows.Where(r => r.Last == null);
        if (status == PaymentStatus.Expired) rows = rows.Where(r => r.Last != null && r.Last.CoverageEndExclusive <= today);
        if (status == PaymentStatus.ExpiringSoon) rows = rows.Where(r => r.Last != null && r.Last.CoverageEndExclusive > today && r.Last.CoverageEndExclusive <= soonEnd);
        if (status == PaymentStatus.Current) rows = rows.Where(r => r.Last != null && r.Last.CoverageEndExclusive > soonEnd);
        var count = await rows.CountAsync(cancellationToken);
        var page = await rows.OrderBy(r => r.Student.LastName).ThenBy(r => r.Student.FirstName).ThenBy(r => r.Student.Id).Skip(skip).Take(take)
            .Select(r => new
            {
                r.Student, r.Last,
                PriceId = context.GymPassPrices.Where(p => p.GymId == gymId && p.EffectiveFrom <= today)
                    .OrderByDescending(p => p.EffectiveFrom).Select(p => p.Id).FirstOrDefault()
            }).ToArrayAsync(cancellationToken);
        var ids = page.Where(r => r.PriceId != 0).Select(r => r.PriceId).Distinct().ToArray();
        var prices = await context.GymPassPrices.AsNoTracking().Where(p => p.GymId == gymId && ids.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, cancellationToken);
        return new PaymentStudentPage(page.Select(r => new PaymentSnapshot(r.Student, r.Last, prices.GetValueOrDefault(r.PriceId))).ToArray(), count);
    }
}
