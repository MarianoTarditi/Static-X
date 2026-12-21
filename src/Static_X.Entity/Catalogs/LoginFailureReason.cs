using System.Text.Json.Serialization;

namespace Entity;

/// <summary>Why a sign-in was refused; stored for the audit and never returned to the caller. Never renumber.</summary>
[JsonConverter(typeof(SmartEnumValueJsonConverter<LoginFailureReason>))]
public sealed class LoginFailureReason : SmartEnum<LoginFailureReason>
{
    /// <summary>The UnknownEmail catalog value (1): no person has that email.</summary>
    public static readonly LoginFailureReason UnknownEmail = new(nameof(UnknownEmail), 1);

    /// <summary>The AccountDisabled catalog value (2): the person is blocked on the platform.</summary>
    public static readonly LoginFailureReason AccountDisabled = new(nameof(AccountDisabled), 2);

    /// <summary>The WrongPassword catalog value (3): the password is incorrect.</summary>
    public static readonly LoginFailureReason WrongPassword = new(nameof(WrongPassword), 3);

    /// <summary>The LockedOut catalog value (4): too many failed attempts locked the account.</summary>
    public static readonly LoginFailureReason LockedOut = new(nameof(LockedOut), 4);

    /// <summary>The NotActivated catalog value (5): the account was never activated.</summary>
    public static readonly LoginFailureReason NotActivated = new(nameof(NotActivated), 5);

    /// <summary>The Unenrolled catalog value (6): every gym admission of the person was revoked.</summary>
    public static readonly LoginFailureReason Unenrolled = new(nameof(Unenrolled), 6);

    /// <summary>The NoAccess catalog value (7): the credentials are valid but no session could be issued.</summary>
    public static readonly LoginFailureReason NoAccess = new(nameof(NoAccess), 7);

    /// <summary>Converts a defined numeric value, mirroring an enum cast.</summary>
    public static explicit operator LoginFailureReason(int value) => FromValue(value);

    /// <summary>Creates a fixed catalog instance.</summary>
    private LoginFailureReason(string name, int value) : base(name, value)
    {
    }
}
