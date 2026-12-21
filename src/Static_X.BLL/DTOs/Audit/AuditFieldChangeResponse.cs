namespace BLL.DTOs.Audit;

/// <summary>One audited field with its value before and after the change; null means the value did not exist.</summary>
public sealed class AuditFieldChangeResponse
{
    public AuditFieldChangeResponse(string field, string? before, string? after)
    {
        Field = field;
        Before = before;
        After = after;
    }

    public string Field { get; }
    public string? Before { get; }
    public string? After { get; }
}
