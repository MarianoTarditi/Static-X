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

    /// <summary>Serializes the decision with gym, payment and direct ficha state writers before committing the fact.</summary>
    public async Task<ReceptionAttempt?> AppendAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision, int studentId,
        Func<bool, DateOnly?, DateOnly?, (ReceptionReason Reason, DateTimeOffset OccurredAt, DateOnly BusinessDate)> decide,
        CancellationToken cancellationToken)
    {
        // The gym lock orders cooperative writers; serializable protects the ficha from direct unlinked updates.
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        if (await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken) != 1 ||
            !await context.Gimnasios.AnyAsync(g => g.Id == gymId && g.IsEnabled, cancellationToken) ||
            !await context.GymMemberships.AnyAsync(m => m.GymId == gymId && m.AccountId == actorId &&
                m.Role == role && m.Revision == membershipRevision && m.IsAccepted && m.IsEnabled &&
                !m.IsBlocked && !m.StudentAccessSuspended, cancellationToken))
            throw new UnauthorizedAccessException();

        var student = await context.Alumnos.Where(s => s.GymId == gymId && s.Id == studentId)
            .Select(s => new { s.IsActive }).SingleOrDefaultAsync(cancellationToken);
        if (student is null) return null;

        var payment = await context.Payments.Where(p => p.GymId == gymId && p.StudentId == studentId && p.VoidedAt == null)
            .OrderByDescending(p => p.Sequence).Select(p => new { p.CoverageStart, p.CoverageEndExclusive })
            .FirstOrDefaultAsync(cancellationToken);
        var (reason, occurredAt, businessDate) = decide(student.IsActive, payment?.CoverageStart, payment?.CoverageEndExclusive);
        var attempt = new ReceptionAttempt
        {
            GymId = gymId,
            StudentId = studentId,
            ActorId = actorId,
            OccurredAt = occurredAt,
            BusinessDate = businessDate,
            Reason = reason
        };
        context.ReceptionAttempts.Add(attempt);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return attempt;
    }
}
