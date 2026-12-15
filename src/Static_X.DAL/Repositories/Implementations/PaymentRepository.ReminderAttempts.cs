using System.Security.Cryptography;
using System.Text;
using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Claims and completes local reminder simulations without persisting contact data.</summary>
public sealed partial class PaymentRepository
{
    /// <summary>Lists only the selected gym's matching attempts and omits all verification material.</summary>
    public async Task<(FeeReminderActivityProjection[] Items, int TotalCount)> ReadReminderActivityAsync(int gymId, string actorId,
        Guid revision, FeeReminderAttemptState[]? states, int skip, int take, CancellationToken cancellationToken)
    {
        var authority = AuthorizedRecentGymQuery(gymId, actorId, revision);
        var attempts = context.Set<FeeReminderAttempt>().AsNoTracking().Where(row => row.Simulation.GymId == gymId);
        if (states is not null) attempts = attempts.Where(row => states.Contains(row.State));
        var total = await authority.Select(_ => (int?)attempts.Count()).SingleOrDefaultAsync(cancellationToken)
            ?? throw new UnauthorizedAccessException();
        var items = await attempts.Where(_ => authority.Any()).OrderByDescending(row => row.Simulation.BusinessDate)
            .ThenByDescending(row => row.SimulationId).Skip(skip).Take(take).Select(row => new FeeReminderActivityProjection
            {
                StudentId = row.Simulation.StudentId, StudentName = row.Simulation.StudentName,
                BusinessDate = row.Simulation.BusinessDate, Phase = row.Simulation.Phase, State = row.State
            }).ToArrayAsync(cancellationToken);
        if (items.Length == 0 && !await authority.AnyAsync(cancellationToken)) throw new UnauthorizedAccessException();
        return (items, total);
    }
    /// <summary>Revalidates a pending attempt under the gym mutex and commits its uncertainty before returning it to the simulator.</summary>
    public async Task<(bool Found, long? StartedId)> ClaimReminderAttemptAsync(int gymId, TimeProvider clock,
        Func<DateTimeOffset, (DateOnly Day, TimeOnly Time)> businessClock, Func<FeeReminderSchedule, string, TimeOnly?> stageTime,
        Func<FeeReminderConsent, bool> canUseRecipient, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        if (await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken) != 1) return (false, null);
        var schedule = await context.Set<FeeReminderSchedule>().AsNoTracking().SingleOrDefaultAsync(row => row.GymId == gymId &&
            context.Gimnasios.Any(gym => gym.Id == gymId && gym.IsEnabled), cancellationToken);
        if (schedule is null) return (false, null);

        var (day, localTime) = businessClock(clock.GetUtcNow());
        var readyPhases = new[] { "before", "due", "overdue" }
            .Where(phase => stageTime(schedule, phase) is not { } scheduled || scheduled <= localTime).ToArray();
        var attempt = await context.Set<FeeReminderAttempt>().AsNoTracking().Include(row => row.Simulation)
            .Where(row => row.Simulation.GymId == gymId && row.State == FeeReminderAttemptState.Pending &&
                (row.Simulation.BusinessDate < day || (row.Simulation.BusinessDate == day && readyPhases.Contains(row.Simulation.Phase))))
            .OrderBy(row => row.SimulationId).FirstOrDefaultAsync(cancellationToken);
        if (attempt is null) return (false, null);

        var simulation = attempt.Simulation;
        var outcome = simulation.BusinessDate < day ? FeeReminderAttemptState.Expired :
            stageTime(schedule, simulation.Phase) is null ? FeeReminderAttemptState.ScheduleChanged :
            await RevalidateReminderAttemptAsync(attempt, canUseRecipient, cancellationToken);
        var now = clock.GetUtcNow();
        if (businessClock(now).Day != simulation.BusinessDate) outcome = FeeReminderAttemptState.Expired;
        var started = outcome == FeeReminderAttemptState.Uncertain;
        var affected = await context.Set<FeeReminderAttempt>()
            .Where(row => row.SimulationId == attempt.SimulationId && row.Simulation.GymId == gymId && row.State == FeeReminderAttemptState.Pending)
            .ExecuteUpdateAsync(write => write.SetProperty(row => row.State, outcome)
                .SetProperty(row => row.StartedAt, started ? now : (DateTimeOffset?)null)
                .SetProperty(row => row.CompletedAt, started ? (DateTimeOffset?)null : now), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return (true, started && affected == 1 ? attempt.SimulationId : null);
    }

    /// <summary>Records simulated success only for the exact started attempt in the selected gym.</summary>
    public async Task<bool> CompleteReminderAttemptAsync(int gymId, long simulationId, DateTimeOffset completedAt,
        CancellationToken cancellationToken) => await context.Set<FeeReminderAttempt>()
        .Where(row => row.SimulationId == simulationId && row.Simulation.GymId == gymId && row.State == FeeReminderAttemptState.Uncertain)
        .ExecuteUpdateAsync(write => write.SetProperty(row => row.State, FeeReminderAttemptState.Simulated)
            .SetProperty(row => row.CompletedAt, completedAt), cancellationToken) == 1;

    /// <summary>Checks the exact latest payment and current verification before allowing a simulated attempt.</summary>
    private async Task<FeeReminderAttemptState> RevalidateReminderAttemptAsync(FeeReminderAttempt attempt,
        Func<FeeReminderConsent, bool> canUseRecipient, CancellationToken cancellationToken)
    {
        var simulation = attempt.Simulation;
        var payments = context.Payments.AsNoTracking().Where(payment => payment.GymId == simulation.GymId &&
            payment.StudentId == simulation.StudentId && payment.VoidedAt == null);
        if (!await payments.AnyAsync(payment => payment.Id == attempt.PaymentId && payment.CoverageEndExclusive == simulation.DueOn &&
            !payments.Any(newer => newer.Sequence > payment.Sequence), cancellationToken))
            return FeeReminderAttemptState.CoverageChanged;

        var consent = await VerifiedReminderConsents(simulation.GymId).SingleOrDefaultAsync(row => row.StudentId == simulation.StudentId &&
            context.Alumnos.Any(student => student.GymId == row.GymId && student.Id == row.StudentId && student.IsActive &&
                student.AccountId == row.AccountId), cancellationToken);
        if (consent?.ProtectedRecipient is not { } recipient || BindVerification(recipient) != attempt.VerificationBinding)
            return FeeReminderAttemptState.VerificationChanged;

        return canUseRecipient(consent) ? FeeReminderAttemptState.Uncertain : FeeReminderAttemptState.RecipientUnavailable;
    }

    /// <summary>Identifies this exact randomized ciphertext without copying it or hashing the phone number.</summary>
    private static string BindVerification(string recipient) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(recipient)));
}
