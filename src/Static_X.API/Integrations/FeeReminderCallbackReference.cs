namespace Static_X.API.Integrations;

/// <summary>Formats and recognizes the opaque provider callback data that identifies a fee reminder attempt.</summary>
public static class FeeReminderCallbackReference
{
    /// <summary>Distinguishes reminder references from the unprefixed waiting-list attempt references.</summary>
    public const string Prefix = "fr-";

    /// <summary>Formats the random attempt reference without any gym, student or recipient information.</summary>
    public static string Format(Guid deliveryReference) => Prefix + deliveryReference.ToString("N");

    /// <summary>Accepts only the exact canonical prefixed form produced by <see cref="Format"/>.</summary>
    public static bool TryParse(string? value, out Guid deliveryReference)
    {
        deliveryReference = Guid.Empty;
        if (value is not { Length: 35 } || !value.StartsWith(Prefix, StringComparison.Ordinal)) return false;
        var opaque = value[Prefix.Length..];
        if (!Guid.TryParseExact(opaque, "N", out var parsed) || parsed == Guid.Empty || opaque != parsed.ToString("N")) return false;
        deliveryReference = parsed;
        return true;
    }
}
