using System.Text.Json.Serialization;

namespace Entity;

/// <summary>Supported ordering fields for the paged student roster.</summary>
[JsonConverter(typeof(SmartEnumValueJsonConverter<StudentRosterSort>))]
public sealed class StudentRosterSort : SmartEnum<StudentRosterSort>
{
    /// <summary>The CoverageEnd catalog value (0).</summary>
    public static readonly StudentRosterSort CoverageEnd = new(nameof(CoverageEnd), 0);

    /// <summary>The Student catalog value (1).</summary>
    public static readonly StudentRosterSort Student = new(nameof(Student), 1);

    /// <summary>The LastPayment catalog value (2).</summary>
    public static readonly StudentRosterSort LastPayment = new(nameof(LastPayment), 2);

    /// <summary>Converts a defined numeric value, mirroring an enum cast.</summary>
    public static explicit operator StudentRosterSort(int value) => FromValue(value);

    /// <summary>Creates a fixed catalog instance.</summary>
    private StudentRosterSort(string name, int value) : base(name, value)
    {
    }
}
