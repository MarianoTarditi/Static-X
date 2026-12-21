using System.Text.Json.Serialization;
using Entity;

namespace DAL.Repositories.Models;

/// <summary>The persisted result of a logical gym deletion attempt.</summary>
[JsonConverter(typeof(SmartEnumValueJsonConverter<GymDeletionOutcome>))]
public sealed class GymDeletionOutcome : SmartEnum<GymDeletionOutcome>
{
    /// <summary>The NotFound catalog value (0).</summary>
    public static readonly GymDeletionOutcome NotFound = new(nameof(NotFound), 0);

    /// <summary>The NotSuspended catalog value (1).</summary>
    public static readonly GymDeletionOutcome NotSuspended = new(nameof(NotSuspended), 1);

    /// <summary>The Deleted catalog value (2).</summary>
    public static readonly GymDeletionOutcome Deleted = new(nameof(Deleted), 2);

    /// <summary>Converts a defined numeric value, mirroring an enum cast.</summary>
    public static explicit operator GymDeletionOutcome(int value) => FromValue(value);

    /// <summary>Creates a fixed catalog instance.</summary>
    private GymDeletionOutcome(string name, int value) : base(name, value)
    {
    }
}
