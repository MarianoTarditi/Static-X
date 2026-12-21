using System.Text.Json.Serialization;

namespace Entity;

/// <summary>Actions a permission grants over a module; Full grants every action of that module. Numbers are persisted, never renumber.</summary>
[JsonConverter(typeof(SmartEnumValueJsonConverter<PermissionAction>))]
public sealed class PermissionAction : SmartEnum<PermissionAction>
{
    /// <summary>The View catalog value (1).</summary>
    public static readonly PermissionAction View = new(nameof(View), 1);

    /// <summary>The Create catalog value (2).</summary>
    public static readonly PermissionAction Create = new(nameof(Create), 2);

    /// <summary>The Update catalog value (3).</summary>
    public static readonly PermissionAction Update = new(nameof(Update), 3);

    /// <summary>The Delete catalog value (4).</summary>
    public static readonly PermissionAction Delete = new(nameof(Delete), 4);

    /// <summary>The Full catalog value (5): every action of the module.</summary>
    public static readonly PermissionAction Full = new(nameof(Full), 5);

    /// <summary>Converts a defined numeric value, mirroring an enum cast.</summary>
    public static explicit operator PermissionAction(int value) => FromValue(value);

    /// <summary>Creates a fixed catalog instance.</summary>
    private PermissionAction(string name, int value) : base(name, value)
    {
    }
}
