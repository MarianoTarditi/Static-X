using System.Text.Json.Serialization;
using Entity;

namespace DAL.Repositories.Models;

/// <summary>Result of a routine progress write.</summary>
[JsonConverter(typeof(SmartEnumValueJsonConverter<RoutineProgressWriteOutcome>))]
public sealed class RoutineProgressWriteOutcome : SmartEnum<RoutineProgressWriteOutcome>
{
    /// <summary>The Saved catalog value (0).</summary>
    public static readonly RoutineProgressWriteOutcome Saved = new(nameof(Saved), 0);

    /// <summary>The Forbidden catalog value (1).</summary>
    public static readonly RoutineProgressWriteOutcome Forbidden = new(nameof(Forbidden), 1);

    /// <summary>The StaleRoutine catalog value (2).</summary>
    public static readonly RoutineProgressWriteOutcome StaleRoutine = new(nameof(StaleRoutine), 2);

    /// <summary>The ExerciseNotFound catalog value (3).</summary>
    public static readonly RoutineProgressWriteOutcome ExerciseNotFound = new(nameof(ExerciseNotFound), 3);

    /// <summary>Converts a defined numeric value, mirroring an enum cast.</summary>
    public static explicit operator RoutineProgressWriteOutcome(int value) => FromValue(value);

    /// <summary>Creates a fixed catalog instance.</summary>
    private RoutineProgressWriteOutcome(string name, int value) : base(name, value)
    {
    }
}
