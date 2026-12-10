namespace Entity;

/// <summary>Calculates payment adjustments in whole cents for preview and final validation.</summary>
public static class StudentPaymentAdjustments
{
    public const long MaxEnrollmentFeeCents = 10_000_000_000;
    public const int MaxCashDiscountBasisPoints = 9_999;

    public static (long Fee, long Discount, long Total) Calculate(long baseCents, long enrollmentFeeCents,
        int cashDiscountBasisPoints, bool hasValidPayment, PaymentMethod method)
    {
        var fee = hasValidPayment ? 0 : enrollmentFeeCents;
        var discount = method == PaymentMethod.Cash ? baseCents * cashDiscountBasisPoints / 10_000 : 0;
        return (fee, discount, baseCents + fee - discount);
    }
}
