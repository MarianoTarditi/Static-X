using System.Text.Json.Serialization;

namespace Entity;

/// <summary>Describes account admission independently of live payment access.</summary>
[JsonConverter(typeof(SmartEnumValueJsonConverter<StudentRosterAppAccessState>))]
public sealed class StudentRosterAppAccessState : SmartEnum<StudentRosterAppAccessState>
{
    /// <summary>The NoAccount catalog value (0).</summary>
    public static readonly StudentRosterAppAccessState NoAccount = new(nameof(NoAccount), 0);

    /// <summary>The PendingInvitation catalog value (1).</summary>
    public static readonly StudentRosterAppAccessState PendingInvitation = new(nameof(PendingInvitation), 1);

    /// <summary>The Active catalog value (2).</summary>
    public static readonly StudentRosterAppAccessState Active = new(nameof(Active), 2);

    /// <summary>The InactiveFicha catalog value (3).</summary>
    public static readonly StudentRosterAppAccessState InactiveFicha = new(nameof(InactiveFicha), 3);

    /// <summary>The AccessSuspended catalog value (4).</summary>
    public static readonly StudentRosterAppAccessState AccessSuspended = new(nameof(AccessSuspended), 4);

    /// <summary>The InvitationExpired catalog value (5).</summary>
    public static readonly StudentRosterAppAccessState InvitationExpired = new(nameof(InvitationExpired), 5);

    /// <summary>Converts a defined numeric value, mirroring an enum cast.</summary>
    public static explicit operator StudentRosterAppAccessState(int value) => FromValue(value);

    /// <summary>Creates a fixed catalog instance.</summary>
    private StudentRosterAppAccessState(string name, int value) : base(name, value)
    {
    }
}
