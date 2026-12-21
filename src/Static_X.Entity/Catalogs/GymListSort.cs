using System.Text.Json.Serialization;

namespace Entity;

/// <summary>Whitelisted sort keys for the platform gym list; Id is the backward-compatible default.</summary>
[JsonConverter(typeof(SmartEnumValueJsonConverter<GymListSort>))]
public sealed class GymListSort : SmartEnum<GymListSort>
{
    /// <summary>The Id catalog value (0).</summary>
    public static readonly GymListSort Id = new(nameof(Id), 0);

    /// <summary>The Name catalog value (1); hides the instance Name property only on the GymListSort static surface.</summary>
    public static readonly new GymListSort Name = new(nameof(Name), 1);

    /// <summary>The Status catalog value (2).</summary>
    public static readonly GymListSort Status = new(nameof(Status), 2);

    /// <summary>The Price catalog value (3).</summary>
    public static readonly GymListSort Price = new(nameof(Price), 3);

    /// <summary>Converts a defined numeric value, mirroring an enum cast.</summary>
    public static explicit operator GymListSort(int value) => FromValue(value);

    /// <summary>Creates a fixed catalog instance.</summary>
    private GymListSort(string name, int value) : base(name, value)
    {
    }
}
