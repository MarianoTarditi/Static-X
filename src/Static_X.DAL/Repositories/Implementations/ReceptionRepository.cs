using System.Data;
using System.Globalization;
using DAL.Repositories.Interfaces;
using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Appends a reception fact from a locked same-gym ficha and payment snapshot.</summary>
public sealed partial class ReceptionRepository : IReceptionRepository
{
    private readonly StaticXDbContext context;

    /// <summary>Receives the persistence context for the current scope.</summary>
    public ReceptionRepository(StaticXDbContext context)
    {
        this.context = context;
    }

    /// <summary>Groups admitted visits by stored date with live selected authority in the same read query.</summary>
    public async Task<IReadOnlyList<ReceptionReportDay>> GetReportAsync(int gymId, string actorId, Guid membershipRevision,
        DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        if (to.DayNumber < from.DayNumber || to.DayNumber - from.DayNumber >= 366)
            throw new ArgumentException("Invalid reception report date range.");

        var daily = context.ReceptionAttempts
            .Where(attempt => attempt.GymId == gymId && attempt.BusinessDate >= from && attempt.BusinessDate <= to &&
                (attempt.Reason == ReceptionReason.PaidCoverage || attempt.Reason == ReceptionReason.GracePeriod ||
                    attempt.Reason == ReceptionReason.CoverageExpiringSoon || attempt.Reason == ReceptionReason.AuthorizedException || attempt.Reason == ReceptionReason.DayPass))
            .GroupBy(attempt => new { attempt.GymId, attempt.BusinessDate })
            .Select(group => new { group.Key.GymId, group.Key.BusinessDate, AdmittedVisits = group.Count() });
        // The outer authority row distinguishes an authorized empty period from revoked membership.
        var rows = await (
            from authorizedGymId in AuthorizedHistoryGymQuery(gymId, actorId, membershipRevision)
            join day in daily on authorizedGymId equals day.GymId into days
            from day in days.DefaultIfEmpty()
            select new { BusinessDate = (DateOnly?)day.BusinessDate, AdmittedVisits = (int?)day.AdmittedVisits })
            .ToArrayAsync(cancellationToken);
        if (rows.Length == 0) throw new UnauthorizedAccessException();

        return rows.Where(row => row.BusinessDate.HasValue)
            .Select(row => new ReceptionReportDay(row.BusinessDate!.Value, row.AdmittedVisits ?? 0)).ToArray();
    }

    /// <summary>Aggregates UTC hours when calendar-safe, otherwise streams instants through the business-hour selector.</summary>
    public async Task<IReadOnlyList<ReceptionReportHour>> GetReportHoursAsync(int gymId, string actorId, Guid membershipRevision,
        DateOnly from, DateOnly to, Func<DateTimeOffset, int> businessHour, DateTimeOffset? utcHourAnchor,
        CancellationToken cancellationToken)
    {
        if (to.DayNumber < from.DayNumber || to.DayNumber - from.DayNumber >= 366)
            throw new ArgumentException("Invalid reception report date range.");

        var attempts = context.ReceptionAttempts.Where(attempt => attempt.GymId == gymId &&
            attempt.BusinessDate >= from && attempt.BusinessDate <= to &&
            (attempt.Reason == ReceptionReason.PaidCoverage || attempt.Reason == ReceptionReason.GracePeriod ||
                attempt.Reason == ReceptionReason.CoverageExpiringSoon || attempt.Reason == ReceptionReason.AuthorizedException || attempt.Reason == ReceptionReason.DayPass));
        var counts = new long[7, 24];
        var provider = context.Database.ProviderName;
        if (utcHourAnchor.HasValue && provider is "Microsoft.EntityFrameworkCore.Sqlite" or "Microsoft.EntityFrameworkCore.SqlServer")
        {
            // Application writes persist UTC. SQLite extracts the hour from its ISO text, not unsupported DateTimeOffset members.
            var utcHours = provider == "Microsoft.EntityFrameworkCore.Sqlite"
                ? attempts.Select(attempt => new { attempt.GymId, attempt.BusinessDate, Hour = attempt.OccurredAt.ToString().Substring(11, 2) })
                : attempts.Select(attempt => new { attempt.GymId, attempt.BusinessDate, Hour = attempt.OccurredAt.Hour.ToString() });
            var aggregate = utcHours.GroupBy(row => new { row.GymId, row.BusinessDate, row.Hour })
                .Select(group => new { group.Key.GymId, group.Key.BusinessDate, group.Key.Hour, Count = group.LongCount() });
            var rows = await (
                from authorizedGymId in AuthorizedHistoryGymQuery(gymId, actorId, membershipRevision)
                join hour in aggregate on authorizedGymId equals hour.GymId into hours
                from hour in hours.DefaultIfEmpty()
                select new { BusinessDate = (DateOnly?)hour.BusinessDate, hour.Hour, Count = (long?)hour.Count }).ToArrayAsync(cancellationToken);
            if (rows.Length == 0) throw new UnauthorizedAccessException();
            foreach (var row in rows.Where(row => row.BusinessDate.HasValue && row.Count.HasValue))
            {
                var hour = int.Parse(row.Hour, CultureInfo.InvariantCulture);
                counts[(int)row.BusinessDate!.Value.DayOfWeek, businessHour(utcHourAnchor.Value.AddHours(hour))] += row.Count!.Value;
            }
        }
        else
        {
            // Historical transitions and non-whole-hour offsets require the exact instant; never truncate the visit population.
            var instants = from authorizedGymId in AuthorizedHistoryGymQuery(gymId, actorId, membershipRevision)
                           join attempt in attempts on authorizedGymId equals attempt.GymId into visits
                           from attempt in visits.DefaultIfEmpty()
                           select new { BusinessDate = (DateOnly?)attempt.BusinessDate, OccurredAt = (DateTimeOffset?)attempt.OccurredAt };
            var authorized = false;
            await foreach (var instant in instants.AsAsyncEnumerable().WithCancellation(cancellationToken))
            {
                authorized = true;
                if (instant.BusinessDate is { } date && instant.OccurredAt is { } at)
                    counts[(int)date.DayOfWeek, businessHour(at)]++;
            }
            if (!authorized) throw new UnauthorizedAccessException();
        }

        return Enumerable.Range(0, 7).SelectMany(day => Enumerable.Range(0, 24)
            .Select(hour => new ReceptionReportHour((DayOfWeek)day, hour, counts[day, hour]))).ToArray();
    }

    /// <summary>Aggregates daily decision counts and non-voided door collections for the selected gym.</summary>
    public async Task<ReceptionSummary> GetSummaryAsync(int gymId, string actorId, Guid membershipRevision, DateOnly businessDate,
        CancellationToken cancellationToken)
    {
        await AuthorizeHistoryAsync(gymId, actorId, membershipRevision, cancellationToken);

        var summary = await context.ReceptionAttempts
            .Where(attempt => attempt.GymId == gymId && attempt.BusinessDate == businessDate)
            .GroupBy(attempt => 1)
            .Select(group => new ReceptionSummary
            {
                TotalAttempts = group.Count(),
                AdmittedAttempts = group.Sum(attempt => attempt.Reason == ReceptionReason.PaidCoverage || attempt.Reason == ReceptionReason.GracePeriod ||
                    attempt.Reason == ReceptionReason.CoverageExpiringSoon || attempt.Reason == ReceptionReason.AuthorizedException || attempt.Reason == ReceptionReason.DayPass ? 1 : 0),
                CoverageExpiredDenials = group.Sum(attempt => attempt.Reason == ReceptionReason.CoverageExpired ? 1 : 0),
                InactiveStudentDenials = group.Sum(attempt => attempt.Reason == ReceptionReason.InactiveStudent ? 1 : 0),
                NoPaymentDenials = group.Sum(attempt => attempt.Reason == ReceptionReason.NoPayment ? 1 : 0),
                CoverageNotStartedDenials = group.Sum(attempt => attempt.Reason == ReceptionReason.CoverageNotStarted ? 1 : 0)
            }).SingleOrDefaultAsync(cancellationToken) ?? new ReceptionSummary();

        summary.DoorCollectedCents = await context.Set<ReceptionPaymentLink>()
            .Where(link => link.GymId == gymId && link.Attempt.BusinessDate == businessDate && link.Payment.VoidedAt == null)
            .SumAsync(link => link.Payment.AmountCents, cancellationToken);
        summary.DoorCollectedCents += await context.Set<ReceptionDayPass>()
            .Where(pass => pass.GymId == gymId && pass.BusinessDate == businessDate).SumAsync(pass => pass.AmountCents, cancellationToken);
        summary.CurrentOccupancy = await OpenVisits(gymId).CountAsync(cancellationToken);
        return summary;
    }

    /// <summary>Reads a bounded page of the selected gym's daily facts for a live administrator membership.</summary>
    public async Task<ReceptionHistoryPage> GetHistoryAsync(int gymId, string actorId, Guid membershipRevision, DateOnly businessDate,
        int skip, int take, CancellationToken cancellationToken)
    {
        await AuthorizeHistoryAsync(gymId, actorId, membershipRevision, cancellationToken);

        var attempts = context.ReceptionAttempts.AsNoTracking()
            .Where(attempt => attempt.GymId == gymId && attempt.BusinessDate == businessDate);
        var count = await attempts.CountAsync(cancellationToken);
        var rows = from attempt in attempts
                   join student in context.Alumnos.AsNoTracking()
                       on new { attempt.GymId, attempt.StudentId } equals new { student.GymId, StudentId = student.Id }
                   select new { Attempt = attempt, StudentName = student.FirstName + " " + student.LastName };
        // SQLite cannot order DateTimeOffset directly; persisted UTC values sort identically in its ISO text representation.
        var ordered = context.Database.ProviderName == "Microsoft.EntityFrameworkCore.Sqlite"
            ? rows.OrderByDescending(row => row.Attempt.OccurredAt.ToString())
            : rows.OrderByDescending(row => row.Attempt.OccurredAt);
        var page = await ordered.ThenByDescending(row => row.Attempt.Id).Skip(skip).Take(take)
            .Select(row => new ReceptionHistoryProjection(row.Attempt.Id, row.Attempt.StudentId, row.StudentName, row.Attempt.OccurredAt,
                row.Attempt.ActorId, row.Attempt.Reason, context.Set<ReceptionPaymentLink>()
                    .Where(link => link.GymId == gymId && link.AttemptId == row.Attempt.Id)
                    .Select(link => (long?)link.PaymentId).FirstOrDefault())).ToArrayAsync(cancellationToken);
        return new ReceptionHistoryPage(page, count);
    }

    /// <summary>Requires the same live selected administrator and exact membership revision for reception reads.</summary>
    private async Task AuthorizeHistoryAsync(int gymId, string actorId, Guid membershipRevision, CancellationToken cancellationToken)
    {
        var authorized = await AuthorizedHistoryGymQuery(gymId, actorId, membershipRevision).AnyAsync(cancellationToken);
        if (!authorized) throw new UnauthorizedAccessException();
    }

    /// <summary>Composes the shared live administrator and exact selected membership revision predicate.</summary>
    private IQueryable<int> AuthorizedHistoryGymQuery(int gymId, string actorId, Guid membershipRevision) =>
        from membership in context.GymMemberships
        join gym in context.Gimnasios on membership.GymId equals gym.Id
        where gym.Id == gymId && gym.IsEnabled && membership.AccountId == actorId &&
            membership.Role == AccountRole.GymAdmin && membership.Revision == membershipRevision &&
            membership.IsAccepted && membership.IsEnabled && !membership.IsBlocked && !membership.StudentAccessSuspended
        select membership.GymId;

    /// <summary>Reads the grace and warning settings under the live selected administrator predicate.</summary>
    public async Task<(int GraceDays, int WarningDays)> ReadGraceDaysAsync(int gymId, string actorId, Guid revision, CancellationToken cancellationToken)
    {
        var settings = await (from id in AuthorizedHistoryGymQuery(gymId, actorId, revision)
                              join gym in context.Gimnasios on id equals gym.Id
                              select new { gym.ReceptionGraceDays, gym.ReceptionWarningDays }).SingleOrDefaultAsync(cancellationToken)
            ?? throw new UnauthorizedAccessException();
        return (settings.ReceptionGraceDays, settings.ReceptionWarningDays);
    }

    /// <summary>Updates reception grace and optional warning days under the admission mutex.</summary>
    public async Task<(int GraceDays, int WarningDays)> SetGraceDaysAsync(int gymId, string actorId, Guid revision,
        int graceDays, int? warningDays, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await LockAndAuthorizeAsync(gymId, AccountRole.GymAdmin, actorId, revision, cancellationToken);
        var gym = await context.Gimnasios.SingleAsync(row => row.Id == gymId, cancellationToken);
        gym.ReceptionGraceDays = graceDays;
        if (warningDays is { } days) gym.ReceptionWarningDays = days;
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return (gym.ReceptionGraceDays, gym.ReceptionWarningDays);
    }

    /// <summary>Reads the live selected Student's linked ficha, coverage and reception policy under the tenant mutex.</summary>
    public async Task<(int StudentId, bool Active, DateOnly? Start, DateOnly? End, int GraceDays)?> ReadOwnCoverageAsync(int gymId, string actorId,
        Guid membershipRevision, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        await LockAndAuthorizeAsync(gymId, AccountRole.Student, actorId, membershipRevision, cancellationToken);
        var student = await context.Alumnos.Where(s => s.GymId == gymId && s.AccountId == actorId)
            .Select(s => new { s.Id, s.IsActive }).SingleOrDefaultAsync(cancellationToken);
        if (student is null) return null;

        var coverage = await ReadLatestCoverageAsync(gymId, student.Id, cancellationToken);
        var graceDays = await ReadLockedGraceDaysAsync(gymId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return (student.Id, student.IsActive, coverage.Start, coverage.End, graceDays);
    }

    /// <summary>Serializes the admission decision and consumes a QR pass in the same append, when provided.</summary>
    public async Task<ReceptionAttempt?> AppendAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision, int studentId,
        Func<bool, DateOnly?, DateOnly?, int, int, (ReceptionReason Reason, DateTimeOffset OccurredAt, DateOnly BusinessDate)?> decide,
        CancellationToken cancellationToken, ReceptionPassBinding? pass = null) =>
        (await AppendCoreAsync(gymId, role, actorId, membershipRevision, studentId, null, decide, cancellationToken, pass)).Attempt;

    /// <summary>Resolves a gym-bound DNI lookup inside the same locked admission operation and returns the first name for the verdict.</summary>
    public Task<(ReceptionAttempt? Attempt, string? FirstName)> AppendByDniAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision, string lookup,
        Func<bool, DateOnly?, DateOnly?, int, int, (ReceptionReason Reason, DateTimeOffset OccurredAt, DateOnly BusinessDate)?> decide,
        CancellationToken cancellationToken) =>
        AppendCoreAsync(gymId, role, actorId, membershipRevision, null, lookup, decide, cancellationToken, null);

    /// <summary>Authorizes, resolves the student, and persists the decision and occupancy atomically.</summary>
    private async Task<(ReceptionAttempt? Attempt, string? FirstName)> AppendCoreAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        int? requestedStudentId, string? dniLookup,
        Func<bool, DateOnly?, DateOnly?, int, int, (ReceptionReason Reason, DateTimeOffset OccurredAt, DateOnly BusinessDate)?> decide,
        CancellationToken cancellationToken, ReceptionPassBinding? pass)
    {
        // The gym lock orders cooperative writers; serializable protects the ficha from direct unlinked updates.
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        await LockAndAuthorizeAsync(gymId, role, actorId, membershipRevision, cancellationToken);

        if (pass is not null && (pass.GymId != gymId || pass.StudentId != requestedStudentId ||
            !await HasLiveMembershipAsync(gymId, AccountRole.Student, pass.AccountId, pass.MembershipRevision, cancellationToken) ||
            await ConsumedPassQuery(pass.Id).AnyAsync(cancellationToken)))
            return (null, null);

        var students = context.Alumnos.Where(s => s.GymId == gymId);
        students = dniLookup is null ? students.Where(s => s.Id == requestedStudentId) : students.Where(s => s.DniLookup == dniLookup);
        var student = await students.Select(s => new { s.Id, s.IsActive, s.AccountId, s.FirstName }).SingleOrDefaultAsync(cancellationToken);
        if (student is null || (pass is not null && student.AccountId != pass.AccountId)) return (null, null);
        var studentId = student.Id;

        var coverage = await ReadLatestCoverageAsync(gymId, studentId, cancellationToken);
        var settings = await context.Gimnasios.Where(gym => gym.Id == gymId)
            .Select(gym => new { gym.ReceptionGraceDays, gym.ReceptionWarningDays }).SingleAsync(cancellationToken);
        if (decide(student.IsActive, coverage.Start, coverage.End, settings.ReceptionGraceDays, settings.ReceptionWarningDays) is not { } decision)
            return (null, null);
        if (decision.Reason is ReceptionReason.GracePeriod or ReceptionReason.AuthorizedException or ReceptionReason.DayPass)
            throw new InvalidOperationException("Historical admission reasons cannot authorize new visits.");
        var attempt = new ReceptionAttempt
        {
            GymId = gymId,
            StudentId = studentId,
            ActorId = actorId,
            OccurredAt = decision.OccurredAt,
            BusinessDate = decision.BusinessDate,
            Reason = decision.Reason,
            PassId = pass?.Id
        };
        context.ReceptionAttempts.Add(attempt);
        if ((attempt.Reason is ReceptionReason.PaidCoverage or ReceptionReason.CoverageExpiringSoon) &&
            !await OpenVisits(gymId).AnyAsync(visit => visit.StudentId == studentId, cancellationToken))
        {
            context.Set<ReceptionVisit>().Add(new ReceptionVisit { GymId = gymId, StudentId = studentId, OpeningAttempt = attempt });
        }
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return (attempt, student.FirstName);
    }

    /// <summary>Reads the gym's reception rule within the caller's locked operation.</summary>
    private Task<int> ReadLockedGraceDaysAsync(int gymId, CancellationToken cancellationToken) =>
        context.Gimnasios.Where(gym => gym.Id == gymId).Select(gym => gym.ReceptionGraceDays).SingleAsync(cancellationToken);

    /// <summary>Looks up replay under the tenant mutex without retaining a serializable range lock on the global pass index.</summary>
    private IQueryable<int> ConsumedPassQuery(Guid passId) =>
        context.Database.IsSqlServer()
            ? context.Database.SqlQuery<int>(
                $"SELECT 1 AS [Value] FROM [ReceptionAttempts] WITH (READCOMMITTEDLOCK) WHERE [PassId] = {passId}")
            : context.ReceptionAttempts.Where(attempt => attempt.PassId == passId).Select(_ => 1);

    /// <summary>Acquires the transaction-owned tenant lock and checks live selected authority.</summary>
    private async Task LockAndAuthorizeAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        CancellationToken cancellationToken)
    {
        if (await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken) != 1 ||
            !await context.Gimnasios.AnyAsync(g => g.Id == gymId && g.IsEnabled, cancellationToken) ||
            !await HasLiveMembershipAsync(gymId, role, actorId, membershipRevision, cancellationToken))
            throw new UnauthorizedAccessException();
    }

    /// <summary>Checks the selected membership's current role, admission, state and revision.</summary>
    private Task<bool> HasLiveMembershipAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        CancellationToken cancellationToken) =>
        context.GymMemberships.AnyAsync(m => m.GymId == gymId && m.AccountId == actorId &&
            m.Role == role && m.Revision == membershipRevision && m.IsAccepted && m.IsEnabled &&
            !m.IsBlocked && !m.StudentAccessSuspended, cancellationToken);

    /// <summary>Reads the coverage interval of the most recent non-void payment for this same-gym ficha.</summary>
    private async Task<(DateOnly? Start, DateOnly? End)> ReadLatestCoverageAsync(int gymId, int studentId,
        CancellationToken cancellationToken)
    {
        var payment = await context.Payments.Where(p => p.GymId == gymId && p.StudentId == studentId && p.VoidedAt == null)
            .OrderByDescending(p => p.Sequence).Select(p => new { p.CoverageStart, p.CoverageEndExclusive })
            .FirstOrDefaultAsync(cancellationToken);
        return (payment?.CoverageStart, payment?.CoverageEndExclusive);
    }
}
