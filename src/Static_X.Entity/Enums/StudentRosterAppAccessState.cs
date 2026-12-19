namespace Entity;

/// <summary>Describes account admission independently of live payment access.</summary>
public enum StudentRosterAppAccessState
{
    /// <summary>The ficha has no linked account and no live invitation.</summary>
    NoAccount = 0,
    /// <summary>A live, latest invitation awaits acceptance.</summary>
    PendingInvitation = 1,
    /// <summary>The linked account is admitted to the app.</summary>
    Active = 2,
    /// <summary>An account is linked but the ficha itself is inactive.</summary>
    InactiveFicha = 3,
    /// <summary>The linked membership is blocked, suspended or disabled, or the person account is disabled.</summary>
    AccessSuspended = 4,
    /// <summary>The linked account never completed admission and no live invitation remains.</summary>
    InvitationExpired = 5
}
