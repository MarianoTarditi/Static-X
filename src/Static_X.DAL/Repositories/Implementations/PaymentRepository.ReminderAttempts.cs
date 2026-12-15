using System.Data;
using System.Security.Cryptography;
using System.Text;
using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Claims and completes reminder attempts and records provider evidence without persisting contact data.</summary>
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
                BusinessDate = row.Simulation.BusinessDate, Phase = row.Simulation.Phase, State = row.State,
                DeliveryEvidence = row.DeliveryEvidence, StatusConflict = row.StatusConflict
            }).ToArrayAsync(cancellationToken);
        if (items.Length == 0 && !await authority.AnyAsync(cancellationToken)) throw new UnauthorizedAccessException();
        return (items, total);
    }

    /// <summary>Revalidates a pending attempt under the gym mutex and commits its uncertainty before returning it to the simulator.</summary>
    public async Task<(bool Found, long? StartedId)> ClaimReminderAttemptAsync(int gymId, TimeProvider clock,
        Func<DateTimeOffset, (DateOnly Day, TimeOnly Time)> businessClock, Func<FeeReminderSchedule, string, TimeOnly?> stageTime,
        Func<FeeReminderConsent, bool> canUseRecipient, CancellationToken cancellationToken)
    {
        var (found, claim) = await ClaimReminderCoreAsync(gymId, clock, businessClock, stageTime, canUseRecipient, null, null,
            cancellationToken);
        return (found, claim?.SimulationId);
    }

    /// <summary>Revalidates a pending attempt and commits its frozen sending pair before any provider request may start.</summary>
    public Task<(bool Found, FeeReminderDispatchClaim? Claim)> ClaimReminderDispatchAsync(int gymId, TimeProvider clock,
        Func<DateTimeOffset, (DateOnly Day, TimeOnly Time)> businessClock, Func<FeeReminderSchedule, string, TimeOnly?> stageTime,
        Func<FeeReminderConsent, bool> canUseRecipient, string senderWabaId, string senderPhoneNumberId, CancellationToken cancellationToken)
    {
        if (!ProviderId(senderWabaId) || !ProviderId(senderPhoneNumberId))
            throw new ArgumentException("A valid sending identity is required.");
        return ClaimReminderCoreAsync(gymId, clock, businessClock, stageTime, canUseRecipient, senderWabaId, senderPhoneNumberId,
            cancellationToken);
    }

    /// <summary>Selects the oldest ready attempt, records its revalidated outcome and commits a start marker under the gym mutex.</summary>
    private async Task<(bool Found, FeeReminderDispatchClaim? Claim)> ClaimReminderCoreAsync(int gymId, TimeProvider clock,
        Func<DateTimeOffset, (DateOnly Day, TimeOnly Time)> businessClock, Func<FeeReminderSchedule, string, TimeOnly?> stageTime,
        Func<FeeReminderConsent, bool> canUseRecipient, string? senderWabaId, string? senderPhoneNumberId,
        CancellationToken cancellationToken)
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
        FeeReminderConsent? consent = null;
        FeeReminderAttemptState outcome;
        if (simulation.BusinessDate < day) outcome = FeeReminderAttemptState.Expired;
        else if (stageTime(schedule, simulation.Phase) is null) outcome = FeeReminderAttemptState.ScheduleChanged;
        else (outcome, consent) = await RevalidateReminderAttemptAsync(attempt, canUseRecipient, cancellationToken);
        var now = clock.GetUtcNow();
        if (businessClock(now).Day != simulation.BusinessDate) outcome = FeeReminderAttemptState.Expired;
        var started = outcome == FeeReminderAttemptState.Uncertain;
        var affected = await context.Set<FeeReminderAttempt>()
            .Where(row => row.SimulationId == attempt.SimulationId && row.Simulation.GymId == gymId && row.State == FeeReminderAttemptState.Pending)
            .ExecuteUpdateAsync(write => write.SetProperty(row => row.State, outcome)
                .SetProperty(row => row.StartedAt, started ? now : (DateTimeOffset?)null)
                .SetProperty(row => row.CompletedAt, started ? (DateTimeOffset?)null : now)
                .SetProperty(row => row.SenderWabaId, started ? senderWabaId : null)
                .SetProperty(row => row.SenderPhoneNumberId, started ? senderPhoneNumberId : null), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return (true, started && affected == 1 && consent is not null
            ? new FeeReminderDispatchClaim(attempt.SimulationId, attempt.DeliveryReference, consent) : null);
    }

    /// <summary>Records simulated success only for the exact started local attempt in the selected gym.</summary>
    public async Task<bool> CompleteReminderAttemptAsync(int gymId, long simulationId, DateTimeOffset completedAt,
        CancellationToken cancellationToken) => await context.Set<FeeReminderAttempt>()
        .Where(row => row.SimulationId == simulationId && row.Simulation.GymId == gymId &&
            row.State == FeeReminderAttemptState.Uncertain && row.SenderWabaId == null)
        .ExecuteUpdateAsync(write => write.SetProperty(row => row.State, FeeReminderAttemptState.Simulated)
            .SetProperty(row => row.CompletedAt, completedAt), cancellationToken) == 1;

    /// <summary>Records the single provider observation for the exact started dispatch; later calls cannot change it.</summary>
    public async Task<bool> CompleteReminderDispatchAsync(int gymId, long simulationId, Guid deliveryReference,
        FeeReminderDeliveryOutcome outcome, string? providerMessageId, DateTimeOffset completedAt, CancellationToken cancellationToken)
    {
        // A provider-unavailable outcome is never final; it is released through ReleaseReminderDispatchAsync instead.
        if (gymId <= 0 || simulationId <= 0 || deliveryReference == Guid.Empty || !Enum.IsDefined(outcome) ||
            outcome == FeeReminderDeliveryOutcome.ProviderUnavailable ||
            (outcome == FeeReminderDeliveryOutcome.Accepted) != (providerMessageId is not null) ||
            providerMessageId is not null && !ProviderMessageId(providerMessageId))
            throw new ArgumentException("Invalid reminder dispatch observation.");
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        if (await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken) != 1) return false;
        var attempt = await context.Set<FeeReminderAttempt>().SingleOrDefaultAsync(row => row.SimulationId == simulationId &&
            row.Simulation.GymId == gymId, cancellationToken);
        if (attempt is null) return false;
        await context.Entry(attempt).ReloadAsync(cancellationToken);
        if (attempt.State != FeeReminderAttemptState.Uncertain || attempt.DeliveryReference != deliveryReference ||
            attempt.SenderWabaId is null) return false;

        attempt.State = outcome switch
        {
            FeeReminderDeliveryOutcome.Accepted => FeeReminderAttemptState.ProviderAccepted,
            FeeReminderDeliveryOutcome.Rejected => FeeReminderAttemptState.ProviderRejected,
            _ => FeeReminderAttemptState.DispatchAmbiguous
        };
        attempt.ProviderMessageId = providerMessageId;
        // Callback and HTTP evidence have separate owners; neither can overwrite the other's identifier or facts.
        if (attempt.StatusMessageId is not null && (outcome == FeeReminderDeliveryOutcome.Rejected ||
            providerMessageId is not null && !string.Equals(providerMessageId, attempt.StatusMessageId, StringComparison.Ordinal)))
            attempt.StatusConflict = true;
        attempt.CompletedAt = completedAt;
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Closes an exact started dispatch whose recipient became unreadable before any provider request.</summary>
    public async Task<bool> AbandonReminderDispatchAsync(int gymId, long simulationId, Guid deliveryReference, DateTimeOffset completedAt,
        CancellationToken cancellationToken) => await context.Set<FeeReminderAttempt>()
        .Where(row => row.SimulationId == simulationId && row.Simulation.GymId == gymId && row.DeliveryReference == deliveryReference &&
            row.State == FeeReminderAttemptState.Uncertain && row.SenderWabaId != null && row.StatusMessageId == null)
        .ExecuteUpdateAsync(write => write.SetProperty(row => row.State, FeeReminderAttemptState.RecipientUnavailable)
            .SetProperty(row => row.CompletedAt, completedAt)
            .SetProperty(row => row.SenderWabaId, (string?)null)
            .SetProperty(row => row.SenderPhoneNumberId, (string?)null), cancellationToken) == 1;

    /// <summary>Returns an exact started dispatch to Pending when the provider provably accepted nothing and no evidence exists.</summary>
    public async Task<bool> ReleaseReminderDispatchAsync(int gymId, long simulationId, Guid deliveryReference,
        CancellationToken cancellationToken) => await context.Set<FeeReminderAttempt>()
        .Where(row => row.SimulationId == simulationId && row.Simulation.GymId == gymId && row.DeliveryReference == deliveryReference &&
            row.State == FeeReminderAttemptState.Uncertain && row.SenderWabaId != null && row.ProviderMessageId == null &&
            row.StatusMessageId == null && row.DeliveryEvidence == FeeReminderDeliveryEvidence.None && !row.StatusConflict)
        .ExecuteUpdateAsync(write => write.SetProperty(row => row.State, FeeReminderAttemptState.Pending)
            .SetProperty(row => row.StartedAt, (DateTimeOffset?)null)
            .SetProperty(row => row.CompletedAt, (DateTimeOffset?)null)
            .SetProperty(row => row.SenderWabaId, (string?)null)
            .SetProperty(row => row.SenderPhoneNumberId, (string?)null), cancellationToken) == 1;

    /// <summary>Accumulates authenticated status evidence for the exact reference, tenant and frozen sending pair.</summary>
    public async Task<bool> RecordReminderDeliveryStatusAsync(int gymId, Guid deliveryReference, string wabaId, string phoneNumberId,
        string messageId, FeeReminderDeliveryEvidence evidence, CancellationToken cancellationToken)
    {
        if (gymId <= 0 || deliveryReference == Guid.Empty || !ProviderId(wabaId) || !ProviderId(phoneNumberId) ||
            !ProviderMessageId(messageId) || evidence == FeeReminderDeliveryEvidence.None || ((int)evidence & ~15) != 0)
            return false;
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        if (await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken) != 1) return false;
        var attempt = await context.Set<FeeReminderAttempt>().SingleOrDefaultAsync(row => row.DeliveryReference == deliveryReference &&
            row.Simulation.GymId == gymId, cancellationToken);
        if (attempt is null) return false;
        await context.Entry(attempt).ReloadAsync(cancellationToken);
        if (attempt.DeliveryReference != deliveryReference || attempt.StartedAt is null ||
            attempt.State is not (FeeReminderAttemptState.Uncertain or FeeReminderAttemptState.ProviderAccepted or
                FeeReminderAttemptState.ProviderRejected or FeeReminderAttemptState.DispatchAmbiguous) ||
            !string.Equals(attempt.SenderWabaId, wabaId, StringComparison.Ordinal) ||
            !string.Equals(attempt.SenderPhoneNumberId, phoneNumberId, StringComparison.Ordinal)) return false;

        var conflicting = attempt.StatusMessageId is not null && !string.Equals(attempt.StatusMessageId, messageId, StringComparison.Ordinal) ||
            attempt.ProviderMessageId is not null && !string.Equals(attempt.ProviderMessageId, messageId, StringComparison.Ordinal) ||
            await context.Set<FeeReminderAttempt>().AnyAsync(row => row.SimulationId != attempt.SimulationId &&
                row.SenderWabaId == wabaId && row.SenderPhoneNumberId == phoneNumberId &&
                (row.ProviderMessageId == messageId || row.StatusMessageId == messageId), cancellationToken);
        if (conflicting) attempt.StatusConflict = true;
        else
        {
            attempt.StatusMessageId = messageId;
            attempt.DeliveryEvidence |= evidence;
            if (attempt.State == FeeReminderAttemptState.ProviderRejected) attempt.StatusConflict = true;
        }
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return !conflicting;
    }

    /// <summary>Checks the exact latest payment and current verification before allowing an attempt to start.</summary>
    private async Task<(FeeReminderAttemptState State, FeeReminderConsent? Consent)> RevalidateReminderAttemptAsync(
        FeeReminderAttempt attempt, Func<FeeReminderConsent, bool> canUseRecipient, CancellationToken cancellationToken)
    {
        var simulation = attempt.Simulation;
        var payments = context.Payments.AsNoTracking().Where(payment => payment.GymId == simulation.GymId &&
            payment.StudentId == simulation.StudentId && payment.VoidedAt == null);
        if (!await payments.AnyAsync(payment => payment.Id == attempt.PaymentId && payment.CoverageEndExclusive == simulation.DueOn &&
            !payments.Any(newer => newer.Sequence > payment.Sequence), cancellationToken))
            return (FeeReminderAttemptState.CoverageChanged, null);

        var consent = await VerifiedReminderConsents(simulation.GymId).AsNoTracking().SingleOrDefaultAsync(row =>
            row.StudentId == simulation.StudentId && context.Alumnos.Any(student => student.GymId == row.GymId &&
                student.Id == row.StudentId && student.IsActive && student.AccountId == row.AccountId), cancellationToken);
        if (consent?.ProtectedRecipient is not { } recipient || BindVerification(recipient) != attempt.VerificationBinding)
            return (FeeReminderAttemptState.VerificationChanged, null);

        return canUseRecipient(consent) ? (FeeReminderAttemptState.Uncertain, consent) : (FeeReminderAttemptState.RecipientUnavailable, null);
    }

    /// <summary>Accepts only digits-only provider identifiers of bounded length.</summary>
    private static bool ProviderId(string? value) => value is { Length: > 0 and <= 32 } && value.All(c => c is >= '0' and <= '9');

    /// <summary>Accepts only bounded printable ASCII provider message identifiers.</summary>
    private static bool ProviderMessageId(string? value) => value is { Length: > 0 and <= 512 } && value.All(c => c is >= '!' and <= '~');

    /// <summary>Identifies this exact randomized ciphertext without copying it or hashing the phone number.</summary>
    private static string BindVerification(string recipient) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(recipient)));
}
