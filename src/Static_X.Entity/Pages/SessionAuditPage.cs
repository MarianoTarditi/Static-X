namespace Entity;

/// <summary>One page of session audit records and the total that matched the filters.</summary>
public sealed class SessionAuditPage
{
    public SessionAuditPage(IReadOnlyList<SessionAuditEntry> items, int totalCount)
    {
        Items = items;
        TotalCount = totalCount;
    }

    public IReadOnlyList<SessionAuditEntry> Items { get; }
    public int TotalCount { get; }
}
