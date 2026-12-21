using System.Text.Json.Serialization;

namespace Entity;

/// <summary>Outcome of a login email change request.</summary>
[JsonConverter(typeof(SmartEnumValueJsonConverter<LoginEmailChangeStatus>))]
public sealed class LoginEmailChangeStatus : SmartEnum<LoginEmailChangeStatus>
{
    /// <summary>The Success catalog value (0).</summary>
    public static readonly LoginEmailChangeStatus Success = new(nameof(Success), 0);

    /// <summary>The Invalid catalog value (1).</summary>
    public static readonly LoginEmailChangeStatus Invalid = new(nameof(Invalid), 1);

    /// <summary>The PendingInvitation catalog value (2).</summary>
    public static readonly LoginEmailChangeStatus PendingInvitation = new(nameof(PendingInvitation), 2);

    /// <summary>The UnavailableEmail catalog value (3).</summary>
    public static readonly LoginEmailChangeStatus UnavailableEmail = new(nameof(UnavailableEmail), 3);

    /// <summary>The DeliveryUnavailable catalog value (4).</summary>
    public static readonly LoginEmailChangeStatus DeliveryUnavailable = new(nameof(DeliveryUnavailable), 4);

    /// <summary>Converts a defined numeric value, mirroring an enum cast.</summary>
    public static explicit operator LoginEmailChangeStatus(int value) => FromValue(value);

    /// <summary>Creates a fixed catalog instance.</summary>
    private LoginEmailChangeStatus(string name, int value) : base(name, value)
    {
    }
}
