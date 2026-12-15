using System.Globalization;
using Microsoft.AspNetCore.DataProtection;
using System.Security.Cryptography;
using BLL.DTOs.Payments;
using Entity;

namespace BLL;

/// <summary>Evaluates payment reminder eligibility and processes opted-in simulated or real reminder delivery.</summary>
public sealed partial class PaymentService
{
    /// <summary>Validates the activity filter and returns the selected administrator's page of attempts.</summary>
    public async Task<ReminderActivityResponse> ReadReminderActivityAsync(int gymId, string actorId, Guid revision,
        ReminderActivityRequest request, CancellationToken cancellationToken)
    {
        ValidateCashClosingScope(gymId, AccountRole.GymAdmin, actorId, revision);
        ArgumentNullException.ThrowIfNull(request);
        var skip = ((long)request.Page - 1) * request.PageSize;
        if (request.Page < 1 || request.PageSize is < 1 or > 100 || skip > int.MaxValue)
            throw new ArgumentException("Invalid reminder activity page.", nameof(request));

        FeeReminderAttemptState[]? states = request.Status switch
        {
            null => null,
            "pending" => [FeeReminderAttemptState.Pending],
            "simulated" => [FeeReminderAttemptState.Simulated],
            "uncertain" => [FeeReminderAttemptState.Uncertain],
            "accepted" => [FeeReminderAttemptState.ProviderAccepted],
            "rejected" => [FeeReminderAttemptState.ProviderRejected],
            "ambiguous" => [FeeReminderAttemptState.DispatchAmbiguous],
            "omitted" => [FeeReminderAttemptState.ScheduleChanged, FeeReminderAttemptState.CoverageChanged,
                FeeReminderAttemptState.VerificationChanged, FeeReminderAttemptState.RecipientUnavailable, FeeReminderAttemptState.Expired],
            _ => throw new ArgumentException("Invalid reminder activity status.", nameof(request))
        };
        var (items, total) = await repository.ReadReminderActivityAsync(gymId, actorId, revision, states, (int)skip, request.PageSize, cancellationToken);
        return new ReminderActivityResponse(mapper.Map<ReminderActivityItemResponse[]>(items), request.Page, request.PageSize, total);
    }
    /// <summary>Evaluates today's scheduled simulations for a gym selected by the hosted worker.</summary>
    public async Task<bool> RunScheduledReminderSimulationsAsync(int gymId, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gymId);
        var today = PaymentCoveragePolicy.BusinessDate(time.GetUtcNow());
        var complete = true;
        foreach (var phase in new[] { "before", "due", "overdue" })
        {
            var result = await repository.RecordScheduledReminderSimulationAsync(gymId, today, phase,
                ReminderDates(today, phase), ClassifyReminder, schedule => DueReminderTime(schedule, phase, today), cancellationToken);
            complete &= result.HasValue;
        }
        return complete;
    }

    /// <summary>Checks the local date and scheduled time after acquiring the gym lock.</summary>
    private TimeOnly? DueReminderTime(FeeReminderSchedule schedule, string phase, DateOnly today)
    {
        var now = time.GetUtcNow();
        return PaymentCoveragePolicy.BusinessDate(now) == today && ReminderStageTime(schedule, phase) is { } scheduled &&
            scheduled <= PaymentCoveragePolicy.BusinessTime(now) ? scheduled : null;
    }
    /// <summary>Returns the selected gym's local reminder times and enabled stages.</summary>
    public async Task<FeeReminderScheduleSettings> ReadReminderScheduleAsync(int gymId, string actorId, Guid revision, CancellationToken cancellationToken)
    {
        ValidateCashClosingScope(gymId, AccountRole.GymAdmin, actorId, revision);
        var schedule = await repository.ReadReminderScheduleAsync(gymId, actorId, revision, cancellationToken);
        return new FeeReminderScheduleSettings
        {
            BeforeEnabled = schedule.BeforeEnabled, BeforeTime = FormatReminderTime(schedule.BeforeTime),
            DueEnabled = schedule.DueEnabled, DueTime = FormatReminderTime(schedule.DueTime),
            OverdueEnabled = schedule.OverdueEnabled, OverdueTime = FormatReminderTime(schedule.OverdueTime)
        };
    }

    /// <summary>Validates and replaces all reminder stage settings for the selected gym.</summary>
    public Task SaveReminderScheduleAsync(int gymId, string actorId, Guid revision, FeeReminderScheduleSettings request, CancellationToken cancellationToken)
    {
        ValidateCashClosingScope(gymId, AccountRole.GymAdmin, actorId, revision);
        ArgumentNullException.ThrowIfNull(request);
        if (request.BeforeEnabled is not { } before || request.DueEnabled is not { } due || request.OverdueEnabled is not { } overdue ||
            !TimeOnly.TryParseExact(request.BeforeTime, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var beforeTime) ||
            !TimeOnly.TryParseExact(request.DueTime, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dueTime) ||
            !TimeOnly.TryParseExact(request.OverdueTime, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var overdueTime))
            throw new ArgumentException("Invalid reminder schedule.", nameof(request));
        return repository.SaveReminderScheduleAsync(new FeeReminderSchedule
        {
            GymId = gymId, BeforeEnabled = before, BeforeTime = beforeTime, DueEnabled = due, DueTime = dueTime,
            OverdueEnabled = overdue, OverdueTime = overdueTime
        }, actorId, revision, cancellationToken);
    }

    /// <summary>Validates the caller scope and delegates the student's reminder consent operation.</summary>
    public async Task<FeeReminderConsentResponse> FeeReminderConsentAsync(int gymId, string actorId, Guid revision, bool? authorize,
        CancellationToken cancellationToken)
    {
        ValidateFeeReminderScope(gymId, actorId, revision);
        var consent = await repository.FeeReminderConsentAsync(gymId, actorId, revision, authorize, time.GetUtcNow(), cancellationToken);
        return new FeeReminderConsentResponse(consent?.GrantedAt, consent is { VerifiedAt: not null, ProtectedRecipient: not null },
            consent?.ChallengeExpiresAt > time.GetUtcNow());
    }

    /// <summary>Issues a short-lived code for a canonical number after explicit reminder consent.</summary>
    public async Task<FeeReminderChallengeResponse> StartFeeReminderVerificationAsync(int gymId, string actorId, Guid revision,
        FeeReminderVerificationRequest request, CancellationToken cancellationToken)
    {
        ValidateFeeReminderScope(gymId, actorId, revision);
        ArgumentNullException.ThrowIfNull(request);
        if (request.Phone is not { } phone || !WaitlistWhatsAppService.IsCanonicalPhone(phone))
            throw new ArgumentException("Invalid sender number.", nameof(request));
        var code = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var consent = await repository.FeeReminderConsentAsync(gymId, actorId, revision, null, time.GetUtcNow(), cancellationToken,
            WaitlistWhatsAppService.Digest("fee-reminder-sender:" + phone), WaitlistWhatsAppService.Digest("fee-reminder-challenge:" + code), TimeSpan.FromMinutes(10));
        return new FeeReminderChallengeResponse(FeeReminderChallengeResponse.Prefix + code,
            consent?.ChallengeExpiresAt ?? throw new InvalidOperationException("Missing verification deadline."));
    }

    /// <summary>Checks proof from authenticated ingress without allowing reuse of a waitlist code.</summary>
    public Task<bool> VerifyFeeReminderAsync(int trustedGymId, string sender, string challenge, CancellationToken cancellationToken)
    {
        if (trustedGymId <= 0 || !WaitlistWhatsAppService.IsCanonicalPhone(sender) || challenge is not { Length: 64 } ||
            !challenge.All(c => c is >= '0' and <= '9' or >= 'A' and <= 'F')) return Task.FromResult(false);
        return repository.VerifyFeeReminderAsync(trustedGymId, WaitlistWhatsAppService.Digest("fee-reminder-sender:" + sender),
            WaitlistWhatsAppService.Digest("fee-reminder-challenge:" + challenge), time,
            consent => ProtectReminderRecipient(consent, sender), cancellationToken);
    }

    /// <summary>Encrypts the verified sender for the exact consent scope.</summary>
    private string ProtectReminderRecipient(FeeReminderConsent consent, string sender) => ReminderRecipientScope(consent).Protect(sender);

    /// <summary>Derives the protector bound to the gym, account, student and membership revision.</summary>
    private IDataProtector ReminderRecipientScope(FeeReminderConsent consent) => reminderRecipientProtector
        .CreateProtector(consent.GymId.ToString(CultureInfo.InvariantCulture))
        .CreateProtector(consent.AccountId)
        .CreateProtector(consent.StudentId.ToString(CultureInfo.InvariantCulture))
        .CreateProtector(consent.MembershipRevision.ToString("N"));

    /// <summary>Processes a bounded batch through the real transport when registered, otherwise through the local simulator.</summary>
    public async Task ProcessReminderAttemptsAsync(int gymId, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gymId);
        if (reminderDeliveryTransport is not null)
        {
            await DispatchReminderAttemptsAsync(gymId, reminderDeliveryTransport, cancellationToken);
            return;
        }
        if (reminderDeliverySimulator is null) return;
        for (var processed = 0; processed < 100; processed++)
        {
            var (found, startedId) = await repository.ClaimReminderAttemptAsync(gymId, time,
                now => (PaymentCoveragePolicy.BusinessDate(now), PaymentCoveragePolicy.BusinessTime(now)),
                ReminderStageTime, CanUseReminderRecipient, cancellationToken);
            if (!found) break;
            if (startedId is not { } id) continue;
            await reminderDeliverySimulator.SimulateAsync(id, cancellationToken);
            if (!await repository.CompleteReminderAttemptAsync(gymId, id, time.GetUtcNow(), cancellationToken))
                throw new InvalidOperationException("The simulated reminder attempt could not be completed.");
        }
    }

    /// <summary>Validates the protected recipient and original sender proof without disclosing either.</summary>
    private bool CanUseReminderRecipient(FeeReminderConsent consent) => ReadReminderRecipient(consent) is not null;

    /// <summary>Decrypts the scoped recipient only when it still matches the original sender proof; otherwise returns null.</summary>
    private string? ReadReminderRecipient(FeeReminderConsent consent)
    {
        if (consent.ProtectedRecipient is null) return null;
        try
        {
            var sender = ReminderRecipientScope(consent).Unprotect(consent.ProtectedRecipient);
            return WaitlistWhatsAppService.IsCanonicalPhone(sender) &&
                WaitlistWhatsAppService.Digest("fee-reminder-sender:" + sender) == consent.SenderDigest ? sender : null;
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException)
        {
            return null;
        }
    }

    /// <summary>Rejects malformed membership scope before persistence.</summary>
    private static void ValidateFeeReminderScope(int gymId, string actorId, Guid revision)
    {
        if (gymId <= 0 || revision == Guid.Empty || string.IsNullOrWhiteSpace(actorId) || actorId.Length > 450 || actorId.Any(char.IsControl))
            throw new UnauthorizedAccessException();
    }

    /// <summary>Previews reminder eligibility for the selected stage using the Buenos Aires business date.</summary>
    public async Task<PaymentReminderPreviewResponse> ReadReminderPreviewAsync(int gymId, string actorId, Guid revision,
        PaymentReminderPreviewRequest request, CancellationToken cancellationToken)
    {
        ValidateCashClosingScope(gymId, AccountRole.GymAdmin, actorId, revision);
        ArgumentNullException.ThrowIfNull(request);
        var skip = ((long)request.Page - 1) * request.PageSize;
        if (request.Page < 1 || request.PageSize is < 1 or > 100 || skip > int.MaxValue)
            throw new ArgumentException("Invalid reminder preview page.", nameof(request));
        var today = PaymentCoveragePolicy.BusinessDate(time.GetUtcNow());
        var dates = ReminderDates(today, request.Phase);
        var schedule = await repository.ReadReminderScheduleAsync(gymId, actorId, revision, cancellationToken);
        var scheduledTime = ReminderStageTime(schedule, request.Phase);
        if (scheduledTime is null) return new PaymentReminderPreviewResponse(today, [], request.Page, request.PageSize, 0);
        var (items, total) = await repository.ReadReminderPreviewAsync(gymId, actorId, revision, dates, (int)skip, request.PageSize, cancellationToken);
        return new PaymentReminderPreviewResponse(today,
            items.Select(row => new PaymentReminderCandidateResponse(row.StudentId, row.StudentName, row.DueOn, ClassifyReminder(row))).ToArray(),
            request.Page, request.PageSize, total, FormatReminderTime(scheduledTime));
    }

    /// <summary>Records only the outcomes for the previewed business date and selected stage.</summary>
    public Task<int?> RecordReminderSimulationAsync(int gymId, string actorId, Guid revision, RecordReminderSimulationRequest request,
        CancellationToken cancellationToken)
    {
        ValidateCashClosingScope(gymId, AccountRole.GymAdmin, actorId, revision);
        ArgumentNullException.ThrowIfNull(request);
        var today = PaymentCoveragePolicy.BusinessDate(time.GetUtcNow());
        var dates = ReminderDates(today, request.Phase);
        if (request.BusinessDate != today) return Task.FromResult<int?>(null);
        return repository.RecordReminderSimulationAsync(gymId, actorId, revision, today, request.Phase, dates, ClassifyReminder,
            schedule => ReminderStageTime(schedule, request.Phase), cancellationToken);
    }

    /// <summary>Returns saved simulation outcomes from the selected gym.</summary>
    public async Task<ReminderSimulationHistoryResponse> ReadReminderSimulationHistoryAsync(int gymId, string actorId, Guid revision,
        CashClosingHistoryRequest request, CancellationToken cancellationToken)
    {
        ValidateCashClosingScope(gymId, AccountRole.GymAdmin, actorId, revision);
        ArgumentNullException.ThrowIfNull(request);
        var skip = ((long)request.Page - 1) * request.PageSize;
        if (request.Page < 1 || request.PageSize is < 1 or > 100 || skip > int.MaxValue)
            throw new ArgumentException("Invalid reminder history page.", nameof(request));
        var (items, total) = await repository.ReadReminderSimulationHistoryAsync(gymId, actorId, revision, (int)skip, request.PageSize, cancellationToken);
        return new ReminderSimulationHistoryResponse(items.Select(row => new ReminderSimulationItemResponse(row.StudentId, row.StudentName,
            row.BusinessDate, row.DueOn, row.Phase, row.DeliveryStatus, FormatReminderTime(row.ScheduledTime))).ToArray(), request.Page, request.PageSize, total);
    }

    /// <summary>Resolves the coverage dates that match a reminder milestone today.</summary>
    private static DateOnly[] ReminderDates(DateOnly today, string phase) => phase switch
        {
            "before" => [today.AddDays(3)],
            "due" => [today],
            "overdue" => [today.AddDays(-2), today.AddDays(-7), today.AddDays(-12)],
            _ => throw new ArgumentException("Invalid reminder phase.", "request")
        };

    /// <summary>Prioritizes the renewal exclusion over contact eligibility.</summary>
    private static string ClassifyReminder(PaymentReminderCandidate row) => row.HasRenewed ? "renewed" :
        !row.HasConsent ? "noConsent" : !row.HasVerifiedWhatsApp ? "unverifiedWhatsApp" : "eligible";

    /// <summary>Returns a local scheduled time only for an enabled stage.</summary>
    private static TimeOnly? ReminderStageTime(FeeReminderSchedule schedule, string phase) => phase switch
    {
        "before" when schedule.BeforeEnabled => schedule.BeforeTime,
        "due" when schedule.DueEnabled => schedule.DueTime,
        "overdue" when schedule.OverdueEnabled => schedule.OverdueTime,
        _ => null
    };

    /// <summary>Formats the local calendar time for the API contract.</summary>
    private static string? FormatReminderTime(TimeOnly? time) => time?.ToString("HH:mm", CultureInfo.InvariantCulture);
}
