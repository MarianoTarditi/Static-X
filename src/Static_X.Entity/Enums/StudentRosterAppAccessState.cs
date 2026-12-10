namespace Entity;

/// <summary>Describes account admission independently of live payment access.</summary>
public enum StudentRosterAppAccessState
{
    NoAccount,
    PendingInvitation,
    Active,
    Unavailable
}
