using DAL.Repositories.Interfaces;
using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Reads the append-only audit tables, scoping session records to the people of a gym unless the platform asks.</summary>
public sealed class AuditRepository : IAuditRepository
{
    private readonly StaticXDbContext context;

    /// <summary>Receives the persistence context for the current scope.</summary>
    public AuditRepository(StaticXDbContext context)
    {
        this.context = context;
    }

    /// <summary>Filters fee collection records by period, student, actor and event, newest first, and pages them.</summary>
    public async Task<PaymentAuditPage> PaymentEntriesAsync(int gymId, DateTime fromUtc, DateTime toUtc, string? student, string? user,
        PaymentAuditEvent? auditEvent, int offset, int take, CancellationToken ct)
    {
        var query = context.PaymentAuditEntries.AsNoTracking()
            .Where(row => row.GymId == gymId && row.OccurredAtUtc >= fromUtc && row.OccurredAtUtc < toUtc);
        if (!string.IsNullOrEmpty(student))
        {
            var text = student.ToUpper();
            query = query.Where(row => row.StudentName != null && row.StudentName.ToUpper().Contains(text));
        }
        if (!string.IsNullOrEmpty(user))
        {
            var text = user.ToUpper();
            query = query.Where(row => row.ActorName.ToUpper().Contains(text) ||
                context.Users.Any(person => person.Id == row.ActorId && person.NormalizedEmail!.Contains(text)));
        }
        if (auditEvent is not null) query = query.Where(row => row.Event == auditEvent);
        var count = await query.CountAsync(ct);
        var items = await query.OrderByDescending(row => row.Id).Skip(offset).Take(take).ToArrayAsync(ct);
        return new PaymentAuditPage(items, count);
    }

    /// <summary>Reads every audit record of a same-gym student, oldest first, with the coverage of its latest valid payment.</summary>
    public async Task<StudentPaymentTrail?> StudentTrailAsync(int gymId, int studentId, CancellationToken ct)
    {
        var student = await context.Alumnos.AsNoTracking().Where(s => s.GymId == gymId && s.Id == studentId)
            .Select(s => new { s.FirstName, s.LastName, s.DeletedAt }).SingleOrDefaultAsync(ct);
        if (student is null) return null;
        var entries = await context.PaymentAuditEntries.AsNoTracking().Where(row => row.GymId == gymId && row.StudentId == studentId)
            .OrderBy(row => row.Id).ToArrayAsync(ct);
        var valid = context.Payments.AsNoTracking().Where(p => p.GymId == gymId && p.StudentId == studentId && p.VoidedAt == null);
        var current = await valid.OrderByDescending(p => p.Sequence).Select(p => (DateOnly?)p.CoverageEndExclusive).FirstOrDefaultAsync(ct);
        return new StudentPaymentTrail(studentId, AuditClient.DisplayName(student.FirstName, student.LastName, null), student.DeletedAt != null,
            entries, current, await valid.CountAsync(ct));
    }

    /// <summary>Reads sign-ins started in the period and every later event of those people, so the caller can tell how each session ended.</summary>
    public async Task<SessionAuditSlice> SessionsAsync(int? gymId, DateTime fromUtc, DateTime toUtc, string? user, CancellationToken ct)
    {
        var logins = await Scoped(gymId, user).Where(row => row.Event == SessionAuditEvent.LoginSucceeded &&
            row.OccurredAtUtc >= fromUtc && row.OccurredAtUtc < toUtc).ToArrayAsync(ct);
        if (logins.Length == 0) return new SessionAuditSlice(logins, Array.Empty<SessionAuditEntry>());
        var people = logins.Select(row => row.AccountId!).Distinct().ToArray();
        var later = await context.SessionAuditEntries.AsNoTracking()
            .Where(row => row.AccountId != null && people.Contains(row.AccountId) && row.OccurredAtUtc >= fromUtc &&
                row.Event != SessionAuditEvent.LoginSucceeded && row.Event != SessionAuditEvent.LoginFailed)
            .ToArrayAsync(ct);
        return new SessionAuditSlice(logins, later);
    }

    /// <summary>Filters the full session event log by period, person and event, newest first, and pages it.</summary>
    public async Task<SessionAuditPage> SessionEventsAsync(int? gymId, DateTime fromUtc, DateTime toUtc, string? user, SessionAuditEvent? auditEvent,
        int offset, int take, CancellationToken ct)
    {
        var query = Scoped(gymId, user).Where(row => row.OccurredAtUtc >= fromUtc && row.OccurredAtUtc < toUtc);
        if (auditEvent is not null) query = query.Where(row => row.Event == auditEvent);
        var count = await query.CountAsync(ct);
        var items = await query.OrderByDescending(row => row.Id).Skip(offset).Take(take).ToArrayAsync(ct);
        return new SessionAuditPage(items, count);
    }

    /// <summary>Limits session records to people with a membership in the gym (any state), or to everyone for the platform, and filters by person.</summary>
    private IQueryable<SessionAuditEntry> Scoped(int? gymId, string? user)
    {
        var query = context.SessionAuditEntries.AsNoTracking();
        if (gymId is int gym)
            query = query.Where(row => row.AccountId != null &&
                context.GymMemberships.Any(m => m.GymId == gym && m.AccountId == row.AccountId));
        if (!string.IsNullOrEmpty(user))
        {
            var text = user.ToUpper();
            query = query.Where(row => row.Email.ToUpper().Contains(text) || context.Users.Any(person => person.Id == row.AccountId &&
                (person.FirstName + " " + person.LastName).ToUpper().Contains(text)));
        }
        return query;
    }
}
