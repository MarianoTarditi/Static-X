using System.Text.Json.Serialization;

namespace Entity;

/// <summary>Kinds of student lifecycle movements persisted by number.</summary>
[JsonConverter(typeof(SmartEnumValueJsonConverter<StudentMovementKind>))]
public sealed class StudentMovementKind : SmartEnum<StudentMovementKind>
{
    /// <summary>The Registration catalog value (1).</summary>
    public static readonly StudentMovementKind Registration = new(nameof(Registration), 1);

    /// <summary>The Deactivation catalog value (2).</summary>
    public static readonly StudentMovementKind Deactivation = new(nameof(Deactivation), 2);

    /// <summary>The Reactivation catalog value (3).</summary>
    public static readonly StudentMovementKind Reactivation = new(nameof(Reactivation), 3);

    /// <summary>Converts a defined numeric value, mirroring an enum cast.</summary>
    public static explicit operator StudentMovementKind(int value) => FromValue(value);

    /// <summary>Creates a fixed catalog instance.</summary>
    private StudentMovementKind(string name, int value) : base(name, value)
    {
    }
}
