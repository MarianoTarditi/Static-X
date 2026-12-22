using System.Text.Json.Serialization;

namespace Entity;

/// <summary>Audited events of the fee collection; numbers are persisted and exposed in API contracts, never renumber.</summary>
[JsonConverter(typeof(SmartEnumValueJsonConverter<PaymentAuditEvent>))]
public sealed class PaymentAuditEvent : SmartEnum<PaymentAuditEvent>
{
    /// <summary>The PaymentRegistered catalog value (1): a fee payment was registered.</summary>
    public static readonly PaymentAuditEvent PaymentRegistered = new(nameof(PaymentRegistered), 1);

    /// <summary>The PaymentVoided catalog value (2): the latest payment of a student was voided.</summary>
    public static readonly PaymentAuditEvent PaymentVoided = new(nameof(PaymentVoided), 2);

    /// <summary>The PriceChanged catalog value (3): the general gym tariff was set or changed.</summary>
    public static readonly PaymentAuditEvent PriceChanged = new(nameof(PriceChanged), 3);

    /// <summary>The CashClosed catalog value (4): the business day's cash was closed.</summary>
    public static readonly PaymentAuditEvent CashClosed = new(nameof(CashClosed), 4);

    /// <summary>Converts a defined numeric value, mirroring an enum cast.</summary>
    public static explicit operator PaymentAuditEvent(int value) => FromValue(value);

    /// <summary>Creates a fixed catalog instance.</summary>
    private PaymentAuditEvent(string name, int value) : base(name, value)
    {
    }
}
