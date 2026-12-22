using System.Text.Json.Serialization;

namespace Entity;

/// <summary>Audited session events; numbers are persisted and exposed in API contracts, never renumber.</summary>
[JsonConverter(typeof(SmartEnumValueJsonConverter<SessionAuditEvent>))]
public sealed class SessionAuditEvent : SmartEnum<SessionAuditEvent>
{
    /// <summary>The LoginSucceeded catalog value (1): a sign-in created a session.</summary>
    public static readonly SessionAuditEvent LoginSucceeded = new(nameof(LoginSucceeded), 1);

    /// <summary>The LoginFailed catalog value (2): a sign-in was refused.</summary>
    public static readonly SessionAuditEvent LoginFailed = new(nameof(LoginFailed), 2);

    /// <summary>The Logout catalog value (3): the user closed the current session.</summary>
    public static readonly SessionAuditEvent Logout = new(nameof(Logout), 3);

    /// <summary>The SessionRevoked catalog value (4): the user closed another of their sessions.</summary>
    public static readonly SessionAuditEvent SessionRevoked = new(nameof(SessionRevoked), 4);

    /// <summary>The OtherSessionsRevoked catalog value (5): the user closed every other session at once; one row per closed session.</summary>
    public static readonly SessionAuditEvent OtherSessionsRevoked = new(nameof(OtherSessionsRevoked), 5);

    /// <summary>The SessionReplaced catalog value (6): a new sign-in in the same browser replaced the previous session.</summary>
    public static readonly SessionAuditEvent SessionReplaced = new(nameof(SessionReplaced), 6);

    /// <summary>The PasswordChanged catalog value (7): the user changed the password, which ends every session.</summary>
    public static readonly SessionAuditEvent PasswordChanged = new(nameof(PasswordChanged), 7);

    /// <summary>The PasswordReset catalog value (8): the password was reset by email, which ends every session.</summary>
    public static readonly SessionAuditEvent PasswordReset = new(nameof(PasswordReset), 8);

    /// <summary>The BlockedByAdministrator catalog value (9): a platform administrator blocked the person, which ends every session.</summary>
    public static readonly SessionAuditEvent BlockedByAdministrator = new(nameof(BlockedByAdministrator), 9);

    /// <summary>Converts a defined numeric value, mirroring an enum cast.</summary>
    public static explicit operator SessionAuditEvent(int value) => FromValue(value);

    /// <summary>Creates a fixed catalog instance.</summary>
    private SessionAuditEvent(string name, int value) : base(name, value)
    {
    }
}
