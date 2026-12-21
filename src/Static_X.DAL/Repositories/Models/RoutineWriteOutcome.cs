using System.Text.Json.Serialization;
using Entity;

namespace DAL.Repositories.Models;

/// <summary>Result of a routine write.</summary>
[JsonConverter(typeof(SmartEnumValueJsonConverter<RoutineWriteOutcome>))]
public sealed class RoutineWriteOutcome : SmartEnum<RoutineWriteOutcome>
{
    /// <summary>The Published catalog value (0).</summary>
    public static readonly RoutineWriteOutcome Published = new(nameof(Published), 0);

    /// <summary>The NotFound catalog value (1).</summary>
    public static readonly RoutineWriteOutcome NotFound = new(nameof(NotFound), 1);

    /// <summary>The Forbidden catalog value (2).</summary>
    public static readonly RoutineWriteOutcome Forbidden = new(nameof(Forbidden), 2);

    /// <summary>The RevisionConflict catalog value (3).</summary>
    public static readonly RoutineWriteOutcome RevisionConflict = new(nameof(RevisionConflict), 3);

    /// <summary>The DuplicateName catalog value (4).</summary>
    public static readonly RoutineWriteOutcome DuplicateName = new(nameof(DuplicateName), 4);

    /// <summary>The Deleted catalog value (5).</summary>
    public static readonly RoutineWriteOutcome Deleted = new(nameof(Deleted), 5);

    /// <summary>Converts a defined numeric value, mirroring an enum cast.</summary>
    public static explicit operator RoutineWriteOutcome(int value) => FromValue(value);

    /// <summary>Creates a fixed catalog instance.</summary>
    private RoutineWriteOutcome(string name, int value) : base(name, value)
    {
    }
}
