using System.Text.Json.Serialization;

namespace Entity;

/// <summary>Account roles; numbers 1-4 and names are persisted and exposed in API contracts.</summary>
[JsonConverter(typeof(SmartEnumValueJsonConverter<AccountRole>))]
public sealed class AccountRole : SmartEnum<AccountRole>
{
    /// <summary>The GymAdmin catalog value (1).</summary>
    public static readonly AccountRole GymAdmin = new(nameof(GymAdmin), 1);

    /// <summary>The Trainer catalog value (2).</summary>
    public static readonly AccountRole Trainer = new(nameof(Trainer), 2);

    /// <summary>The Student catalog value (3).</summary>
    public static readonly AccountRole Student = new(nameof(Student), 3);

    /// <summary>The SuperAdmin catalog value (4).</summary>
    public static readonly AccountRole SuperAdmin = new(nameof(SuperAdmin), 4);

    /// <summary>Converts a defined numeric value, mirroring an enum cast.</summary>
    public static explicit operator AccountRole(int value) => FromValue(value);

    /// <summary>Creates a fixed catalog instance.</summary>
    private AccountRole(string name, int value) : base(name, value)
    {
    }
}
