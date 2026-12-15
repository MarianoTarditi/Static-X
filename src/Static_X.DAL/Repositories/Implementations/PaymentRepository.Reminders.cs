using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Reads reminder candidates and their current authorization and verification status.</summary>
public sealed partial class PaymentRepository
{
    /// <summary>Pages current coverage candidates and checks purpose-specific consent against their live membership.</summary>
    public async Task<(PaymentReminderCandidate[] Items, int TotalCount)> ReadReminderPreviewAsync(int gymId, string actorId, Guid revision,
        DateOnly[] targetDates, int skip, int take, CancellationToken cancellationToken)
    {
        var authority = AuthorizedRecentGymQuery(gymId, actorId, revision);
        var candidates = ReminderCandidates(gymId, targetDates, false);
        var count = await authority.Select(_ => (int?)candidates.Count()).SingleOrDefaultAsync(cancellationToken)
            ?? throw new UnauthorizedAccessException();
        var items = await candidates.Where(_ => authority.Any()).OrderBy(row => row.DueOn).ThenBy(row => row.StudentId)
            .Skip(skip).Take(take).ToArrayAsync(cancellationToken);
        if (items.Length == 0 && !await authority.AnyAsync(cancellationToken)) throw new UnauthorizedAccessException();
        return (items, count);
    }

    /// <summary>Projects the most recent matching coverage and detects superseding renewals when requested.</summary>
    private IQueryable<PaymentReminderCandidate> ReminderCandidates(int gymId, DateOnly[] targetDates, bool includeRenewed)
    {
        var validPayments = context.Payments.AsNoTracking().Where(p => p.GymId == gymId && p.VoidedAt == null);
        var matching = validPayments.Where(p => targetDates.Contains(p.CoverageEndExclusive));
        var newer = includeRenewed ? matching : validPayments;
        var candidates = from payment in matching
                         join student in context.Alumnos.AsNoTracking() on new { payment.GymId, payment.StudentId }
                             equals new { student.GymId, StudentId = student.Id }
                         where student.IsActive && !newer.Any(next => next.StudentId == payment.StudentId && next.Sequence > payment.Sequence)
                         select new { student.Id, student.FirstName, student.LastName, student.AccountId, Date = payment.CoverageEndExclusive,
                             payment.Sequence, PaymentId = payment.Id };
        var validConsents = LiveReminderConsents(gymId);
        var verified = VerifiedReminderConsents(gymId);
        return candidates.Select(row => new PaymentReminderCandidate
        {
            StudentId = row.Id, StudentName = row.FirstName + " " + row.LastName, DueOn = row.Date, PaymentId = row.PaymentId,
            HasConsent = validConsents.Any(consent => consent.StudentId == row.Id && consent.AccountId == row.AccountId),
            HasVerifiedWhatsApp = verified.Any(consent => consent.StudentId == row.Id && consent.AccountId == row.AccountId),
            HasRenewed = includeRenewed && validPayments.Any(next => next.StudentId == row.Id && next.Sequence > row.Sequence),
            ProtectedRecipient = includeRenewed ? verified.Where(consent => consent.StudentId == row.Id && consent.AccountId == row.AccountId)
                .Select(consent => consent.ProtectedRecipient).FirstOrDefault() : null
        });
    }

    /// <summary>Composes active reminder consents with their current membership scope.</summary>
    private IQueryable<FeeReminderConsent> LiveReminderConsents(int gymId) =>
        from consent in context.Set<FeeReminderConsent>().AsNoTracking()
        join member in context.GymMemberships on new { consent.GymId, consent.AccountId }
            equals new { member.GymId, member.AccountId }
        where consent.GymId == gymId && consent.RevokedAt == null && consent.MembershipRevision == member.Revision &&
            member.Role == AccountRole.Student && member.IsAccepted && member.IsEnabled && !member.IsBlocked && !member.StudentAccessSuspended
        select consent;

    /// <summary>Restricts live consents to completed verifications with a protected destination.</summary>
    private IQueryable<FeeReminderConsent> VerifiedReminderConsents(int gymId) => LiveReminderConsents(gymId)
        .Where(consent => consent.VerifiedAt != null && consent.SenderDigest != null && consent.ChallengeDigest == null && consent.ProtectedRecipient != null);

    /// <summary>Records a bounded set of first simulation outcomes under the tenant lock.</summary>
    public async Task<int?> RecordReminderSimulationAsync(int gymId, string actorId, Guid revision, DateOnly businessDate, string phase,
        DateOnly[] targetDates, Func<PaymentReminderCandidate, string> classify, Func<FeeReminderSchedule, TimeOnly?> scheduledTime,
        CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        if (await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken) != 1 ||
            !await AuthorizedRecentGymQuery(gymId, actorId, revision).AnyAsync(cancellationToken)) throw new UnauthorizedAccessException();
        var schedule = await context.Set<FeeReminderSchedule>().AsNoTracking().SingleOrDefaultAsync(row => row.GymId == gymId, cancellationToken);
        var localTime = scheduledTime(schedule ?? new FeeReminderSchedule { GymId = gymId });
        if (localTime is null) return null;
        var count = await SaveReminderOutcomesAsync(gymId, businessDate, phase, targetDates, classify, localTime.Value, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return count;
    }

    /// <summary>Records scheduled outcomes for enabled gyms with an explicitly saved calendar.</summary>
    public async Task<int?> RecordScheduledReminderSimulationAsync(int gymId, DateOnly businessDate, string phase,
        DateOnly[] targetDates, Func<PaymentReminderCandidate, string> classify, Func<FeeReminderSchedule, TimeOnly?> dueTime,
        CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        if (await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken) != 1) return 0;
        var schedule = await context.Set<FeeReminderSchedule>().AsNoTracking().SingleOrDefaultAsync(row => row.GymId == gymId &&
            context.Gimnasios.Any(gym => gym.Id == gymId && gym.IsEnabled), cancellationToken);
        if (schedule is null || dueTime(schedule) is not { } localTime) return 0;
        var count = await SaveReminderOutcomesAsync(gymId, businessDate, phase, targetDates, classify, localTime, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return count;
    }

    /// <summary>Persists first eligibility outcomes and binds eligible attempts inside the caller's locked transaction.</summary>
    private async Task<int?> SaveReminderOutcomesAsync(int gymId, DateOnly businessDate, string phase, DateOnly[] targetDates,
        Func<PaymentReminderCandidate, string> classify, TimeOnly localTime, CancellationToken cancellationToken)
    {
        const int limit = 2000;
        var existing = context.Set<FeeReminderSimulation>().Where(row => row.GymId == gymId && row.BusinessDate == businessDate && row.Phase == phase);
        var candidates = await ReminderCandidates(gymId, targetDates, true)
            .Where(row => !existing.Any(saved => saved.StudentId == row.StudentId)).Take(limit + 1).ToArrayAsync(cancellationToken);
        if (candidates.Length > limit) return null;
        if (candidates.Length == 0) return 0;
        foreach (var row in candidates)
        {
            var simulation = new FeeReminderSimulation
            {
                GymId = gymId, StudentId = row.StudentId, StudentName = row.StudentName, BusinessDate = businessDate,
                DueOn = row.DueOn, Phase = phase, DeliveryStatus = classify(row), ScheduledTime = localTime
            };
            if (simulation.DeliveryStatus == "eligible" && row.ProtectedRecipient is { } recipient)
                context.Add(new FeeReminderAttempt { Simulation = simulation, PaymentId = row.PaymentId, VerificationBinding = BindVerification(recipient) });
            else
                context.Add(simulation);
        }
        await context.SaveChangesAsync(cancellationToken);
        return candidates.Length;
    }

    /// <summary>Lists saved simulation outcomes in descending insertion order for the selected administrator.</summary>
    public async Task<(FeeReminderSimulation[] Items, int TotalCount)> ReadReminderSimulationHistoryAsync(int gymId, string actorId, Guid revision,
        int skip, int take, CancellationToken cancellationToken)
    {
        var authority = AuthorizedRecentGymQuery(gymId, actorId, revision);
        var rows = context.Set<FeeReminderSimulation>().AsNoTracking().Where(row => row.GymId == gymId);
        var total = await authority.Select(_ => (int?)rows.Count()).SingleOrDefaultAsync(cancellationToken) ?? throw new UnauthorizedAccessException();
        var items = await rows.Where(_ => authority.Any()).OrderByDescending(row => row.Id).Skip(skip).Take(take).ToArrayAsync(cancellationToken);
        if (items.Length == 0 && !await authority.AnyAsync(cancellationToken)) throw new UnauthorizedAccessException();
        return (items, total);
    }
}
