using System.Text.Json.Serialization;

namespace Entity;

/// <summary>Explains why an accepted membership's gym cannot currently be entered.</summary>
[JsonConverter(typeof(SmartEnumValueJsonConverter<GymAvailabilityStatus>))]
public sealed class GymAvailabilityStatus : SmartEnum<GymAvailabilityStatus>
{
    /// <summary>The PendingActivation catalog value (1).</summary>
    public static readonly GymAvailabilityStatus PendingActivation = new(nameof(PendingActivation), 1);

    /// <summary>The Suspended catalog value (2).</summary>
    public static readonly GymAvailabilityStatus Suspended = new(nameof(Suspended), 2);

    /// <summary>Converts a defined numeric value, mirroring an enum cast.</summary>
    public static explicit operator GymAvailabilityStatus(int value) => FromValue(value);

    /// <summary>Creates a fixed catalog instance.</summary>
    private GymAvailabilityStatus(string name, int value) : base(name, value)
    {
    }
}
