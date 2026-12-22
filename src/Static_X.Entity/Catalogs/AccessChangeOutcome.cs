using System.Text.Json.Serialization;

namespace Entity;

/// <summary>Results of a guarded access change; numbers are stable, never renumber.</summary>
[JsonConverter(typeof(SmartEnumValueJsonConverter<AccessChangeOutcome>))]
public sealed class AccessChangeOutcome : SmartEnum<AccessChangeOutcome>
{
    /// <summary>The Applied catalog value (1): the change was stored or was already in place.</summary>
    public static readonly AccessChangeOutcome Applied = new(nameof(Applied), 1);

    /// <summary>The NotFound catalog value (2): the target does not exist in the actor's scope.</summary>
    public static readonly AccessChangeOutcome NotFound = new(nameof(NotFound), 2);

    /// <summary>The SelfChange catalog value (3): the actor tried to restrict its own account.</summary>
    public static readonly AccessChangeOutcome SelfChange = new(nameof(SelfChange), 3);

    /// <summary>The LastAdministrator catalog value (4): the change would leave no active administrator.</summary>
    public static readonly AccessChangeOutcome LastAdministrator = new(nameof(LastAdministrator), 4);

    /// <summary>The Conflict catalog value (5): the target's current state does not allow the change.</summary>
    public static readonly AccessChangeOutcome Conflict = new(nameof(Conflict), 5);

    /// <summary>Converts a defined numeric value, mirroring an enum cast.</summary>
    public static explicit operator AccessChangeOutcome(int value) => FromValue(value);

    /// <summary>Creates a fixed catalog instance.</summary>
    private AccessChangeOutcome(string name, int value) : base(name, value)
    {
    }
}
