using System.Text.Json.Serialization;

namespace Entity;

/// <summary>Whitelisted sort keys for the gym payment transaction list; PaidOn is the backward-compatible default.</summary>
[JsonConverter(typeof(SmartEnumValueJsonConverter<PaymentTransactionSort>))]
public sealed class PaymentTransactionSort : SmartEnum<PaymentTransactionSort>
{
    /// <summary>The PaidOn catalog value (0).</summary>
    public static readonly PaymentTransactionSort PaidOn = new(nameof(PaidOn), 0);

    /// <summary>The RegisteredAt catalog value (1).</summary>
    public static readonly PaymentTransactionSort RegisteredAt = new(nameof(RegisteredAt), 1);

    /// <summary>The Receipt catalog value (2).</summary>
    public static readonly PaymentTransactionSort Receipt = new(nameof(Receipt), 2);

    /// <summary>The Student catalog value (3).</summary>
    public static readonly PaymentTransactionSort Student = new(nameof(Student), 3);

    /// <summary>The Method catalog value (4).</summary>
    public static readonly PaymentTransactionSort Method = new(nameof(Method), 4);

    /// <summary>The Amount catalog value (5).</summary>
    public static readonly PaymentTransactionSort Amount = new(nameof(Amount), 5);

    /// <summary>Converts a defined numeric value, mirroring an enum cast.</summary>
    public static explicit operator PaymentTransactionSort(int value) => FromValue(value);

    /// <summary>Creates a fixed catalog instance.</summary>
    private PaymentTransactionSort(string name, int value) : base(name, value)
    {
    }
}
