using System.Text.Json.Serialization;

namespace Entity;

/// <summary>Reception decision reasons persisted by name.</summary>
[JsonConverter(typeof(SmartEnumValueJsonConverter<ReceptionReason>))]
public sealed class ReceptionReason : SmartEnum<ReceptionReason>
{
    /// <summary>The InactiveStudent catalog value (1).</summary>
    public static readonly ReceptionReason InactiveStudent = new(nameof(InactiveStudent), 1);

    /// <summary>The NoPayment catalog value (2).</summary>
    public static readonly ReceptionReason NoPayment = new(nameof(NoPayment), 2);

    /// <summary>The CoverageNotStarted catalog value (3).</summary>
    public static readonly ReceptionReason CoverageNotStarted = new(nameof(CoverageNotStarted), 3);

    /// <summary>The CoverageExpired catalog value (4).</summary>
    public static readonly ReceptionReason CoverageExpired = new(nameof(CoverageExpired), 4);

    /// <summary>The PaidCoverage catalog value (5).</summary>
    public static readonly ReceptionReason PaidCoverage = new(nameof(PaidCoverage), 5);

    /// <summary>The CoverageExpiringSoon catalog value (7).</summary>
    public static readonly ReceptionReason CoverageExpiringSoon = new(nameof(CoverageExpiringSoon), 7);

    /// <summary>Converts a defined numeric value, mirroring an enum cast.</summary>
    public static explicit operator ReceptionReason(int value) => FromValue(value);

    /// <summary>Creates a fixed catalog instance.</summary>
    private ReceptionReason(string name, int value) : base(name, value)
    {
    }
}
