using System.Text.Json.Serialization;

namespace Entity;

/// <summary>Live payment coverage status of a student.</summary>
[JsonConverter(typeof(SmartEnumValueJsonConverter<PaymentStatus>))]
public sealed class PaymentStatus : SmartEnum<PaymentStatus>
{
    /// <summary>The NoPayments catalog value (0).</summary>
    public static readonly PaymentStatus NoPayments = new(nameof(NoPayments), 0);

    /// <summary>The Current catalog value (1).</summary>
    public static readonly PaymentStatus Current = new(nameof(Current), 1);

    /// <summary>The ExpiringSoon catalog value (2).</summary>
    public static readonly PaymentStatus ExpiringSoon = new(nameof(ExpiringSoon), 2);

    /// <summary>The Expired catalog value (3).</summary>
    public static readonly PaymentStatus Expired = new(nameof(Expired), 3);

    /// <summary>Converts a defined numeric value, mirroring an enum cast.</summary>
    public static explicit operator PaymentStatus(int value) => FromValue(value);

    /// <summary>Creates a fixed catalog instance.</summary>
    private PaymentStatus(string name, int value) : base(name, value)
    {
    }
}
