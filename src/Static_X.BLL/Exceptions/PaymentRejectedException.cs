namespace BLL.Exceptions;

/// <summary>Signals a payment preview or registration rejected for a specific, user-explainable business reason.</summary>
public sealed class PaymentRejectedException : Exception
{
    /// <summary>Creates the exception with the machine-readable rejection reason, an internal diagnostic message and an optional cause.</summary>
    public PaymentRejectedException(PaymentRejectionReason reason, string message, Exception? innerException = null) : base(message, innerException)
    {
        Reason = reason;
    }

    /// <summary>Gets the machine-readable rejection reason.</summary>
    public PaymentRejectionReason Reason { get; }
}
