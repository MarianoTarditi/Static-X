using System.Text.Json.Serialization;

namespace Entity;

/// <summary>System areas that staff permissions protect; numbers are persisted and exposed in API contracts, never renumber.</summary>
[JsonConverter(typeof(SmartEnumValueJsonConverter<PermissionModule>))]
public sealed class PermissionModule : SmartEnum<PermissionModule>
{
    /// <summary>The Students catalog value (1): student fichas and profiles.</summary>
    public static readonly PermissionModule Students = new(nameof(Students), 1);

    /// <summary>The Payments catalog value (2): fee payments and receipts.</summary>
    public static readonly PermissionModule Payments = new(nameof(Payments), 2);

    /// <summary>The Reception catalog value (3): student check-ins.</summary>
    public static readonly PermissionModule Reception = new(nameof(Reception), 3);

    /// <summary>The Routines catalog value (4): student routines.</summary>
    public static readonly PermissionModule Routines = new(nameof(Routines), 4);

    /// <summary>The Invitations catalog value (5): app access invitations.</summary>
    public static readonly PermissionModule Invitations = new(nameof(Invitations), 5);

    /// <summary>The Audit catalog value (6): audit reports of collections and sessions; never granted by default.</summary>
    public static readonly PermissionModule Audit = new(nameof(Audit), 6);

    /// <summary>Converts a defined numeric value, mirroring an enum cast.</summary>
    public static explicit operator PermissionModule(int value) => FromValue(value);

    /// <summary>Creates a fixed catalog instance.</summary>
    private PermissionModule(string name, int value) : base(name, value)
    {
    }
}
