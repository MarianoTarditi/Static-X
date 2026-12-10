namespace BLL.DTOs.Reception;

/// <summary>Carries the authenticated server-side claims exchanged with the pass protector, never the public API.</summary>
public sealed class ReceptionPassPayload
{
    public Guid Id { get; }
    public int GymId { get; }
    public int StudentId { get; }
    public string AccountId { get; }
    public Guid MembershipRevision { get; }
    public DateTimeOffset ExpiresAt { get; }

    public ReceptionPassPayload(Guid id, int gymId, int studentId, string accountId, Guid membershipRevision, DateTimeOffset expiresAt)
    {
        Id = id;
        GymId = gymId;
        StudentId = studentId;
        AccountId = accountId;
        MembershipRevision = membershipRevision;
        ExpiresAt = expiresAt;
    }
}
