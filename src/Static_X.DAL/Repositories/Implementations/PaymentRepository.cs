using DAL.Repositories.Interfaces;
using DAL.Repositories.Models;
using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Persists gym-isolated prices and payments with revisions and transactional exclusion.</summary>
public sealed class PaymentRepository : IPaymentRepository
{
    private readonly StaticXDbContext context;

    /// <summary>Receives the persistence context for the current scope.</summary>
    public PaymentRepository(StaticXDbContext context) { this.context = context; }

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
            .Select(p => new
            {
                Amount = context.GymPassPrices.Where(price => price.GymId == gymId && price.EffectiveFrom <= p.CoverageEndExclusive)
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

    /// <summary>Counts and pages the same filtered gym ledger joined to current names, including inactive records.</summary>
    public async Task<PaymentTransactionPage> TransactionsAsync(int gymId, DateOnly from, DateOnly to, PaymentMethod? method,
        bool? isVoid, string? studentName, long? paymentId, int skip, int take, CancellationToken cancellationToken)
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

        var count = await rows.CountAsync(cancellationToken);
        var page = await rows.OrderByDescending(r => r.Payment.PaidOn).ThenByDescending(r => r.Payment.Id)
            .Skip(skip).Take(take)
            .Select(r => new PaymentTransactionProjection(r.Payment.Id, r.Payment.StudentId, r.StudentName, r.Payment.PaidOn,
                r.Payment.CreatedAt, r.Payment.Method, r.Payment.AmountCents, r.Payment.VoidedAt != null))
            .ToArrayAsync(cancellationToken);
        return new PaymentTransactionPage(page, count);
    }

    /// <summary>Gets the student record, latest valid payment and price applicable on the requested date.</summary>
    public async Task<PaymentSnapshot?> SnapshotAsync(int gymId, int studentId, DateOnly paidOn, CancellationToken cancellationToken)
    {
        var student = await context.Alumnos.AsNoTracking().SingleOrDefaultAsync(s => s.GymId == gymId && s.Id == studentId, cancellationToken);
        if (student is null) return null;
        var last = await context.Payments.AsNoTracking().Where(p => p.GymId == gymId && p.StudentId == studentId && p.VoidedAt == null)
            .OrderByDescending(p => p.Sequence).FirstOrDefaultAsync(cancellationToken);
        var price = await context.GymPassPrices.AsNoTracking().Where(p => p.GymId == gymId && p.EffectiveFrom <= paidOn)
            .OrderByDescending(p => p.EffectiveFrom).FirstOrDefaultAsync(cancellationToken);
        return new PaymentSnapshot(student, last, price);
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
        if (price.AmountCents is <= 0 or > 10000000000 || string.IsNullOrWhiteSpace(price.CreatedBy)) throw new ArgumentException("Invalid price.");
        var exists = await context.GymPassPrices.AnyAsync(p => p.GymId == price.GymId, cancellationToken);
        if (initial == exists || await context.GymPassPrices.AnyAsync(p => p.GymId == price.GymId && p.EffectiveFrom == price.EffectiveFrom, cancellationToken))
            throw new InvalidOperationException("A price already exists for that effective date. Retry on the next business day.");
        context.GymPassPrices.Add(price);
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
            snapshot.Price?.Id != payment.PriceId || snapshot.Price.AmountCents != payment.AmountCents ||
            snapshot.LastPayment?.Id != payment.PreviousPaymentId || payment.PaidOn > today ||
            (snapshot.LastPayment is not null && payment.PaidOn < snapshot.LastPayment.PaidOn) ||
            !Enum.IsDefined(payment.Method) || payment.Sequence != revision + 1 ||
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
        await transaction.CommitAsync(cancellationToken);
        return payment;
    }

    /// <summary>Voids only the latest nonvoid payment and advances the revision without deleting history.</summary>
    public async Task<bool> VoidAsync(int gymId, int studentId, long paymentId, string actorId, string reason, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        if (await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken) != 1) return false;
        var last = await context.Payments.AsNoTracking().Where(p => p.GymId == gymId && p.StudentId == studentId && p.VoidedAt == null)
            .OrderByDescending(p => p.Sequence).FirstOrDefaultAsync(cancellationToken);
        if (last?.Id != paymentId) throw new InvalidOperationException("Only the last nonvoid payment can be voided.");
        if (string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(reason) || reason.Length > 500) throw new ArgumentException("Invalid void audit.");
        if (await context.Payments.Where(p => p.GymId == gymId && p.StudentId == studentId && p.Id == paymentId && p.VoidedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.VoidedAt, now).SetProperty(p => p.VoidedBy, actorId).SetProperty(p => p.VoidReason, reason), cancellationToken) != 1)
            throw new InvalidOperationException("Payment state changed.");
        await context.Alumnos.Where(s => s.GymId == gymId && s.Id == studentId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.PaymentRevision, x => x.PaymentRevision + 1), cancellationToken);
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

    /// <summary>Projects and pages records with their latest payment and filters coverage without per-row queries.</summary>
    public async Task<PaymentStudentPage> ListAsync(int gymId, string? search, PaymentStatus? status, DateOnly today, int skip, int take, CancellationToken cancellationToken)
    {
        var query = context.Alumnos.AsNoTracking().Where(s => s.GymId == gymId);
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
        var page = await rows.OrderBy(r => r.Student.LastName).ThenBy(r => r.Student.FirstName).ThenBy(r => r.Student.Id).Skip(skip).Take(take).ToArrayAsync(cancellationToken);
        var price = await context.GymPassPrices.AsNoTracking().Where(p => p.GymId == gymId && p.EffectiveFrom <= today).OrderByDescending(p => p.EffectiveFrom).FirstOrDefaultAsync(cancellationToken);
        return new PaymentStudentPage(page.Select(r => new PaymentSnapshot(r.Student, r.Last, price)).ToArray(), count);
    }
}
