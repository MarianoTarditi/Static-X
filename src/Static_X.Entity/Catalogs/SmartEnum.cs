using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;

namespace Entity;

/// <summary>Base class for catalog classes that expose a fixed set of named instances with stable numeric values.</summary>
/// <typeparam name="TEnum">The concrete catalog class.</typeparam>
public abstract class SmartEnum<TEnum> : IEquatable<TEnum>, IComparable<TEnum>, IComparable, IParsable<TEnum>
    where TEnum : SmartEnum<TEnum>
{
    private static readonly Lazy<IReadOnlyList<TEnum>> Items = new(LoadItems);

    /// <summary>Creates a catalog instance with its persisted name and numeric value.</summary>
    protected SmartEnum(string name, int value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        this.Name = name;
        this.Value = value;
    }

    /// <summary>The stable machine-readable name, identical to the former enum member name.</summary>
    public string Name { get; }

    /// <summary>The stable numeric value, identical to the former enum member value.</summary>
    public int Value { get; }

    /// <summary>Every declared instance ordered by numeric value.</summary>
    public static IReadOnlyList<TEnum> All => Items.Value;

    /// <summary>Returns the instance with the given value or throws when it is not defined.</summary>
    public static TEnum FromValue(int value) => TryFromValue(value, out var result)
        ? result
        : throw new ArgumentOutOfRangeException(nameof(value), value, $"Undefined {typeof(TEnum).Name} value.");

    /// <summary>Returns the instance with the given exact name or throws when it is not defined.</summary>
    public static TEnum FromName(string name) => TryFromName(name, out var result)
        ? result
        : throw new ArgumentOutOfRangeException(nameof(name), name, $"Undefined {typeof(TEnum).Name} name.");

    /// <summary>Finds the instance with the given value.</summary>
    public static bool TryFromValue(int value, [NotNullWhen(true)] out TEnum? result)
    {
        result = All.FirstOrDefault(item => item.Value == value);
        return result is not null;
    }

    /// <summary>Finds the instance with the given name using the requested comparison.</summary>
    public static bool TryFromName(string? name, [NotNullWhen(true)] out TEnum? result, bool ignoreCase = false)
    {
        var comparison = ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        result = name is null ? null : All.FirstOrDefault(item => string.Equals(item.Name, name, comparison));
        return result is not null;
    }

    /// <summary>Returns whether the value names a declared instance.</summary>
    public static bool IsDefined(int value) => TryFromValue(value, out _);

    /// <summary>Parses a case-insensitive name or an integer value, as enum binding did.</summary>
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, [MaybeNullWhen(false)] out TEnum result)
    {
        var text = s?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            result = null;
            return false;
        }

        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
            return TryFromValue(number, out result);
        return TryFromName(text, out result, ignoreCase: true);
    }

    /// <summary>Parses a case-insensitive name or an integer value and throws when it is not defined.</summary>
    public static TEnum Parse(string s, IFormatProvider? provider) => TryParse(s, provider, out var result)
        ? result
        : throw new FormatException($"Undefined {typeof(TEnum).Name} '{s}'.");

    /// <summary>Compares two instances by value.</summary>
    public bool Equals(TEnum? other) => other is not null && this.Value == other.Value;

    /// <summary>Compares this instance with another object by value.</summary>
    public override bool Equals(object? obj) => obj is TEnum other && this.Equals(other);

    /// <summary>Returns the hash code of the numeric value.</summary>
    public override int GetHashCode() => this.Value.GetHashCode();

    /// <summary>Returns the stable name.</summary>
    public override string ToString() => this.Name;

    /// <summary>Orders instances by numeric value.</summary>
    public int CompareTo(TEnum? other) => other is null ? 1 : this.Value.CompareTo(other.Value);

    /// <summary>Orders instances by numeric value.</summary>
    public int CompareTo(object? obj) => obj is null ? 1 : this.CompareTo(obj as TEnum ?? throw new ArgumentException("Incompatible catalog type.", nameof(obj)));

    /// <summary>Returns the numeric value, mirroring an enum cast.</summary>
    public static explicit operator int(SmartEnum<TEnum> item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.Value;
    }

    /// <summary>Compares two instances by value.</summary>
    public static bool operator ==(SmartEnum<TEnum>? left, SmartEnum<TEnum>? right) =>
        left is null ? right is null : right is not null && left.Value == right.Value;

    /// <summary>Compares two instances by value.</summary>
    public static bool operator !=(SmartEnum<TEnum>? left, SmartEnum<TEnum>? right) => !(left == right);

    /// <summary>Loads the declared public static instances of the concrete catalog.</summary>
    private static IReadOnlyList<TEnum> LoadItems() => typeof(TEnum)
        .GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
        .Where(field => field.FieldType == typeof(TEnum))
        .Select(field => (TEnum)field.GetValue(null)!)
        .OrderBy(item => item.Value)
        .ToArray();
}
