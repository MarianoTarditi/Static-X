using System.Data;
using DAL.Repositories.Interfaces;
using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Appends a reception fact from a locked same-gym ficha and payment snapshot.</summary>
public sealed class ReceptionRepository : IReceptionRepository
{
    private readonly StaticXDbContext context;

    /// <summary>Receives the persistence context for the current scope.</summary>
    public ReceptionRepository(StaticXDbContext context)
    {
        this.context = context;
    }

    /// <summary>Reads a bounded page of the selected gym's daily facts for a live administrator membership.</summary>
    public async Task<ReceptionHistoryPage> GetHistoryAsync(int gymId, string actorId, Guid membershipRevision, DateOnly businessDate,
        int skip, int take, CancellationToken cancellationToken)
    {
        var authorized = await (
            from membership in context.GymMemberships
            join gym in context.Gimnasios on membership.GymId equals gym.Id
            where gym.Id == gymId && gym.IsEnabled && membership.AccountId == actorId &&
                membership.Role == AccountRole.GymAdmin && membership.Revision == membershipRevision &&
                membership.IsAccepted && membership.IsEnabled && !membership.IsBlocked && !membership.StudentAccessSuspended
            select membership).AnyAsync(cancellationToken);
        if (!authorized) throw new UnauthorizedAccessException();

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
            .Select(row => new ReceptionHistoryProjection(row.Attempt.StudentId, row.StudentName, row.Attempt.OccurredAt,
                row.Attempt.ActorId, row.Attempt.Reason)).ToArrayAsync(cancellationToken);
        return new ReceptionHistoryPage(page, count);
    }

    /// <summary>Reads the live selected Student's explicitly linked ficha and coverage under the tenant mutex.</summary>
    public async Task<(int StudentId, bool Active, DateOnly? Start, DateOnly? End)?> ReadOwnCoverageAsync(int gymId, string actorId,
        Guid membershipRevision, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        await LockAndAuthorizeAsync(gymId, AccountRole.Student, actorId, membershipRevision, cancellationToken);
        var student = await context.Alumnos.Where(s => s.GymId == gymId && s.AccountId == actorId)
            .Select(s => new { s.Id, s.IsActive }).SingleOrDefaultAsync(cancellationToken);
        if (student is null) return null;

        var coverage = await ReadLatestCoverageAsync(gymId, student.Id, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return (student.Id, student.IsActive, coverage.Start, coverage.End);
    }

    /// <summary>Serializes the admission decision and consumes a QR pass in the same append, when provided.</summary>
    public async Task<ReceptionAttempt?> AppendAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision, int studentId,
        Func<bool, DateOnly?, DateOnly?, (ReceptionReason Reason, DateTimeOffset OccurredAt, DateOnly BusinessDate)?> decide,
        CancellationToken cancellationToken, ReceptionPassBinding? pass = null)
    {
        // The gym lock orders cooperative writers; serializable protects the ficha from direct unlinked updates.
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        await LockAndAuthorizeAsync(gymId, role, actorId, membershipRevision, cancellationToken);

        if (pass is not null && (pass.GymId != gymId || pass.StudentId != studentId ||
            !await HasLiveMembershipAsync(gymId, AccountRole.Student, pass.AccountId, pass.MembershipRevision, cancellationToken) ||
            await ConsumedPassQuery(pass.Id).AnyAsync(cancellationToken)))
            return null;

        var student = await context.Alumnos.Where(s => s.GymId == gymId && s.Id == studentId)
            .Select(s => new { s.IsActive, s.AccountId }).SingleOrDefaultAsync(cancellationToken);
        if (student is null || (pass is not null && student.AccountId != pass.AccountId)) return null;

        var coverage = await ReadLatestCoverageAsync(gymId, studentId, cancellationToken);
        if (decide(student.IsActive, coverage.Start, coverage.End) is not { } decision) return null;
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
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return attempt;
    }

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
