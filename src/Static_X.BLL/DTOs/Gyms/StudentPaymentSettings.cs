namespace BLL.DTOs.Gyms;

/// <summary>Defines the automatic enrollment fee and cash discount for student payments.</summary>
public sealed class StudentPaymentSettings
{
    public StudentPaymentSettings() { }
    public required long EnrollmentFeeCents { get; init; }
    public required int CashDiscountBasisPoints { get; init; }
}
