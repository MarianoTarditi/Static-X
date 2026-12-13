using System.Security.Cryptography;
using BLL.DTOs.Payments;
using Entity;

namespace BLL;

/// <summary>Computes preview dates for payment reminders without scheduling delivery.</summary>
public sealed partial class PaymentService
{
    /// <summary>Validates the caller scope and delegates the student's reminder consent operation.</summary>
    public async Task<FeeReminderConsentResponse> FeeReminderConsentAsync(int gymId, string actorId, Guid revision, bool? authorize,
        CancellationToken cancellationToken)
    {
        ValidateFeeReminderScope(gymId, actorId, revision);
        var consent = await repository.FeeReminderConsentAsync(gymId, actorId, revision, authorize, time.GetUtcNow(), cancellationToken);
        return new FeeReminderConsentResponse(consent?.GrantedAt, consent?.VerifiedAt is not null,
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
            WaitlistWhatsAppService.Digest("fee-reminder-challenge:" + challenge), time, cancellationToken);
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
        DateOnly[] dates = request.Phase switch
        {
            "before" => [today.AddDays(3)],
            "due" => [today],
            "overdue" => [today.AddDays(-2), today.AddDays(-7), today.AddDays(-12)],
            _ => throw new ArgumentException("Invalid reminder preview phase.", nameof(request))
        };
        var (items, total) = await repository.ReadReminderPreviewAsync(gymId, actorId, revision, dates, (int)skip, request.PageSize, cancellationToken);
        return new PaymentReminderPreviewResponse(today,
            items.Select(row => new PaymentReminderCandidateResponse(row.StudentId, row.StudentName, row.DueOn,
                !row.HasConsent ? "noConsent" : !row.HasVerifiedWhatsApp ? "unverifiedWhatsApp" : "eligible")).ToArray(),
            request.Page, request.PageSize, total);
    }
}
