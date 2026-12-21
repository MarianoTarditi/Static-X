using System.Text.Json.Serialization;

namespace Entity;

/// <summary>Payment methods. Card is retired for new payments and kept only so historical ledger rows stay readable; never renumber.</summary>
[JsonConverter(typeof(SmartEnumValueJsonConverter<PaymentMethod>))]
public sealed class PaymentMethod : SmartEnum<PaymentMethod>
{
    /// <summary>The Cash catalog value (1).</summary>
    public static readonly PaymentMethod Cash = new(nameof(Cash), 1);

    /// <summary>The Transfer catalog value (2).</summary>
    public static readonly PaymentMethod Transfer = new(nameof(Transfer), 2);

    /// <summary>The Card catalog value (3).</summary>
    public static readonly PaymentMethod Card = new(nameof(Card), 3);

    /// <summary>Converts a defined numeric value, mirroring an enum cast.</summary>
    public static explicit operator PaymentMethod(int value) => FromValue(value);

    /// <summary>Creates a fixed catalog instance.</summary>
    private PaymentMethod(string name, int value) : base(name, value)
    {
    }
}
