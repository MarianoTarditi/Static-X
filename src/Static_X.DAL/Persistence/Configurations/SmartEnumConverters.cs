using Entity;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace DAL;

/// <summary>Stores a catalog instance as its numeric value, exactly as the former enum column.</summary>
public sealed class SmartEnumValueConverter<TEnum> : ValueConverter<TEnum, int> where TEnum : SmartEnum<TEnum>
{
    /// <summary>Creates the value-to-number converter.</summary>
    public SmartEnumValueConverter()
        : base(item => item.Value, value => SmartEnum<TEnum>.FromValue(value))
    {
    }
}

/// <summary>Stores a catalog instance as its stable name, exactly as the former string-converted enum column.</summary>
public sealed class SmartEnumNameConverter<TEnum> : ValueConverter<TEnum, string> where TEnum : SmartEnum<TEnum>
{
    /// <summary>Creates the value-to-name converter.</summary>
    public SmartEnumNameConverter()
        : base(item => item.Name, name => SmartEnum<TEnum>.FromName(name))
    {
    }
}
