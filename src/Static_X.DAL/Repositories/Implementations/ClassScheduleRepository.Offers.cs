using System.Data;
using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Reads own offers and converts or releases exact holds under the existing gym mutex without issuing offers.</summary>
public sealed partial class ClassScheduleRepository
{
    /// <summary>Projects only the selected Student's live offer without exposing other queue identities.</summary>
    public async Task<(ClassWaitlistOfferStatus Status, ClassWaitlistOfferProjection? Offer)> ReadWaitlistOfferAsync(
        int gymId, string actorId, Guid membershipRevision, Guid classId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().ToUniversalTime();
        var offers = from hold in LiveHolds(gymId, now)
                     join entry in ActiveWaitlist(gymId, classId) on hold.EntryId equals entry.Id
                     join student in context.Alumnos on new { hold.GymId, Id = hold.StudentId } equals new { student.GymId, student.Id }
                     where hold.ClassId == classId && student.AccountId == actorId && student.IsActive &&
                         context.GymClassSessions.Any(s => s.GymId == gymId && s.Id == classId && !s.IsCancelled && s.StartsAt > now)
                     select hold;
        var row = await EligibleMembership(gymId, actorId, AccountRole.Student)
            .Where(m => m.Revision == membershipRevision && context.Gimnasios.Any(g => g.Id == gymId && g.IsEnabled))
            .Select(m => new { OfferId = offers.Select(h => (Guid?)h.Id).FirstOrDefault(),
                ExpiresAt = offers.Select(h => (DateTimeOffset?)h.ExpiresAt).FirstOrDefault() })
            .SingleOrDefaultAsync(cancellationToken);
        if (row is null) return (ClassWaitlistOfferStatus.Forbidden, null);
        return row.OfferId is { } id && row.ExpiresAt is { } deadline
            ? (ClassWaitlistOfferStatus.Saved, new ClassWaitlistOfferProjection(id, deadline))
            : (ClassWaitlistOfferStatus.NotFound, null);
    }

    /// <summary>Revalidates ownership, coverage and a strict deadline before atomically resolving the exact offer and entry.</summary>
    public async Task<ClassWaitlistOfferStatus> WriteWaitlistOfferAsync(int gymId, string actorId, Guid membershipRevision,
        Guid classId, Guid offerId, bool decline, Func<DateTimeOffset, DateOnly> businessDate, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        if (!await LockAndAuthorizeAsync(gymId, actorId, membershipRevision, AccountRole.Student, cancellationToken))
            return ClassWaitlistOfferStatus.Forbidden;

        var studentId = await context.Alumnos.Where(s => s.GymId == gymId && s.AccountId == actorId && s.IsActive)
            .Select(s => (int?)s.Id).SingleOrDefaultAsync(cancellationToken);
        if (studentId is not { } fichaId) return ClassWaitlistOfferStatus.NotFound;
        var hold = await context.ClassWaitlistHolds.SingleOrDefaultAsync(h => h.GymId == gymId && h.ClassId == classId &&
            h.Id == offerId && h.StudentId == fichaId, cancellationToken);
        if (hold is null) return ClassWaitlistOfferStatus.NotFound;
        var entry = await context.ClassWaitlistEntries.SingleAsync(e => e.GymId == gymId && e.ClassId == classId &&
            e.StudentId == fichaId && e.Id == hold.EntryId, cancellationToken);
        var session = await TargetClass(gymId, classId).SingleAsync(cancellationToken);
        var ownBooking = await ActiveBookings(gymId, classId).AnyAsync(b => b.StudentId == fichaId, cancellationToken);
        var now = clock.GetUtcNow().ToUniversalTime();

        if (session.IsCancelled) return ClassWaitlistOfferStatus.Closed;
        if (hold.ClosedAt is not null)
        {
            if (decline && hold.ClosureReason == ClassWaitlistHoldClosureReason.Declined) return ClassWaitlistOfferStatus.Saved;
            if (!decline && hold.ClosureReason == ClassWaitlistHoldClosureReason.Confirmed && ownBooking)
                return await CoveredStudents(gymId, businessDate(now)).AnyAsync(s => s.Id == fichaId, cancellationToken)
                    ? ClassWaitlistOfferStatus.Saved : ClassWaitlistOfferStatus.CoverageRequired;
            return ClassWaitlistOfferStatus.Closed;
        }
        if (now >= hold.ExpiresAt || now >= session.StartsAt)
        {
            CloseOffer(hold, entry, now, ClassWaitlistHoldClosureReason.Expired);
            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return ClassWaitlistOfferStatus.Closed;
        }
        if (entry.ClosedAt is not null) return ClassWaitlistOfferStatus.Closed;
        if (!decline)
        {
            if (!await CoveredStudents(gymId, businessDate(now)).AnyAsync(s => s.Id == fichaId, cancellationToken))
                return ClassWaitlistOfferStatus.CoverageRequired;
            if (await StudentsAtWeeklyLimit(gymId, session.StartsAt).ContainsAsync(fichaId, cancellationToken))
                return ClassWaitlistOfferStatus.WeeklyLimitReached;
            var occupied = await ActiveBookings(gymId, classId).CountAsync(cancellationToken) +
                await LiveHolds(gymId, now).CountAsync(h => h.ClassId == classId, cancellationToken);
            if (ownBooking || occupied > session.Capacity) return ClassWaitlistOfferStatus.Conflict;
            StageBooking(gymId, classId, fichaId, now);
        }
        CloseOffer(hold, entry, now, decline ? ClassWaitlistHoldClosureReason.Declined : ClassWaitlistHoldClosureReason.Confirmed);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ClassWaitlistOfferStatus.Saved;
    }

    /// <summary>Filters unexpired unresolved UTC holds server-side, preserving tick precision on the SQLite relational fixture.</summary>
    private IQueryable<ClassWaitlistHold> LiveHolds(int gymId, DateTimeOffset now)
    {
        // Hold configuration normalizes all persisted instants to UTC. SQLite's canonical UTC text and bound parameters
        // sort chronologically including fractional ticks; its LINQ DateTimeOffset inequality is not translatable.
        if (context.Database.ProviderName == "Microsoft.EntityFrameworkCore.Sqlite")
            return context.ClassWaitlistHolds.FromSqlInterpolated(
                $"SELECT * FROM ClassWaitlistHolds WHERE GymId = {gymId} AND ClosedAt IS NULL AND ExpiresAt > {now}");
        return context.ClassWaitlistHolds.Where(h => h.GymId == gymId && h.ClosedAt == null && h.ExpiresAt > now);
    }

    /// <summary>Excludes expired or resolved offered entries even before the deferred reconciler closes their history.</summary>
    private IQueryable<ClassWaitlistEntry> LiveWaitlist(int gymId, Guid classId, DateTimeOffset now)
    {
        var live = LiveHolds(gymId, now);
        return ActiveWaitlist(gymId, classId).Where(e =>
            !context.ClassWaitlistHolds.Any(h => h.GymId == gymId && h.EntryId == e.Id) || live.Any(h => h.EntryId == e.Id));
    }

    /// <summary>Closes both persisted sides of an offer using one decision instant and matching history reasons.</summary>
    private static void CloseOffer(ClassWaitlistHold hold, ClassWaitlistEntry entry, DateTimeOffset now,
        ClassWaitlistHoldClosureReason reason)
    {
        hold.ClosedAt = now;
        hold.ClosureReason = reason;
        entry.ClosedAt = now;
        entry.ClosureReason = reason switch
        {
            ClassWaitlistHoldClosureReason.Confirmed => ClassWaitlistClosureReason.OfferConfirmed,
            ClassWaitlistHoldClosureReason.Declined => ClassWaitlistClosureReason.OfferDeclined,
            ClassWaitlistHoldClosureReason.Expired => ClassWaitlistClosureReason.OfferExpired,
            ClassWaitlistHoldClosureReason.ClassCancelled => ClassWaitlistClosureReason.ClassCancelled,
            _ => throw new ArgumentOutOfRangeException(nameof(reason))
        };
    }
}
