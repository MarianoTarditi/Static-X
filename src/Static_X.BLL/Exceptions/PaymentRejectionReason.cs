namespace BLL.Exceptions;

/// <summary>Identifies why a payment preview or registration was rejected by business rules.</summary>
public enum PaymentRejectionReason
{
    /// <summary>No general or plan tariff covers the payment period.</summary>
    TariffMissing = 1,

    /// <summary>The student record is inactive.</summary>
    StudentInactive = 2,

    /// <summary>The paid-on date is in the future or precedes the last valid payment.</summary>
    PaidOnOutOfRange = 3,

    /// <summary>The preview token is invalid, expired or no longer matches the revision or business day.</summary>
    StalePreview = 4,

    /// <summary>The idempotency key was already used for a different payment request.</summary>
    IdempotencyConflict = 5,

    /// <summary>The payment method is retired and not accepted for new payments.</summary>
    MethodNotAccepted = 6
}
