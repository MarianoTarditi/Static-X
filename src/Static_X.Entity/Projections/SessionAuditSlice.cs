namespace Entity;

/// <summary>Sign-ins started in a period plus every later event of the same people, from which sessions and how they ended are rebuilt.</summary>
public sealed class SessionAuditSlice
{
    public SessionAuditSlice(IReadOnlyList<SessionAuditEntry> logins, IReadOnlyList<SessionAuditEntry> laterEvents)
    {
        Logins = logins;
        LaterEvents = laterEvents;
    }

    public IReadOnlyList<SessionAuditEntry> Logins { get; }
    public IReadOnlyList<SessionAuditEntry> LaterEvents { get; }
}
