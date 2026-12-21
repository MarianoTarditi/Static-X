using System.Text.Json.Serialization;
using Entity;

namespace BLL.Exceptions;

/// <summary>Identifies why a payment preview or registration was rejected by business rules.</summary>
[JsonConverter(typeof(SmartEnumValueJsonConverter<PaymentRejectionReason>))]
public sealed class PaymentRejectionReason : SmartEnum<PaymentRejectionReason>
{
    /// <summary>The TariffMissing catalog value (1).</summary>
    public static readonly PaymentRejectionReason TariffMissing = new(nameof(TariffMissing), 1);

    /// <summary>The StudentInactive catalog value (2).</summary>
    public static readonly PaymentRejectionReason StudentInactive = new(nameof(StudentInactive), 2);

    /// <summary>The PaidOnOutOfRange catalog value (3).</summary>
    public static readonly PaymentRejectionReason PaidOnOutOfRange = new(nameof(PaidOnOutOfRange), 3);

    /// <summary>The StalePreview catalog value (4).</summary>
    public static readonly PaymentRejectionReason StalePreview = new(nameof(StalePreview), 4);

    /// <summary>The IdempotencyConflict catalog value (5).</summary>
    public static readonly PaymentRejectionReason IdempotencyConflict = new(nameof(IdempotencyConflict), 5);

    /// <summary>The MethodNotAccepted catalog value (6).</summary>
    public static readonly PaymentRejectionReason MethodNotAccepted = new(nameof(MethodNotAccepted), 6);

    /// <summary>Converts a defined numeric value, mirroring an enum cast.</summary>
    public static explicit operator PaymentRejectionReason(int value) => FromValue(value);

    /// <summary>Creates a fixed catalog instance.</summary>
    private PaymentRejectionReason(string name, int value) : base(name, value)
    {
    }
}
