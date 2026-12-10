using BLL.DTOs.Gyms;
using Entity;

namespace BLL;

/// <summary>Validates and returns automatic student payment settings.</summary>
public sealed partial class GymService
{
    /// <summary>Reads the configured adjustments for the selected administrator.</summary>
    public async Task<StudentPaymentSettings> GetStudentPaymentSettingsAsync(int gymId, string actorId, Guid revision, CancellationToken ct)
    {
        ValidateProfileScope(gymId, actorId, revision);
        return ToStudentPaymentSettings(await repository.ReadProfileAsync(gymId, actorId, revision, ct));
    }

    /// <summary>Validates and saves both automatic adjustment values together.</summary>
    public async Task<StudentPaymentSettings> UpdateStudentPaymentSettingsAsync(int gymId, string actorId, Guid revision, StudentPaymentSettings settings, CancellationToken ct)
    {
        ValidateProfileScope(gymId, actorId, revision);
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.EnrollmentFeeCents is < 0 or > StudentPaymentAdjustments.MaxEnrollmentFeeCents ||
            settings.CashDiscountBasisPoints is < 0 or > StudentPaymentAdjustments.MaxCashDiscountBasisPoints)
            throw new ArgumentException("Invalid student payment adjustments.", nameof(settings));
        return ToStudentPaymentSettings(await repository.WriteStudentPaymentSettingsAsync(gymId, actorId, revision,
            settings.EnrollmentFeeCents, settings.CashDiscountBasisPoints, ct));
    }

    /// <summary>Maps only the two student payment adjustment settings.</summary>
    private static StudentPaymentSettings ToStudentPaymentSettings(Gym gym) => new()
    {
        EnrollmentFeeCents = gym.StudentEnrollmentFeeCents, CashDiscountBasisPoints = gym.StudentCashDiscountBasisPoints
    };
}
