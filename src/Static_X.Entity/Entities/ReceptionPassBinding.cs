namespace Entity;

/// <summary>Identifies the selected Student membership and ficha behind a protected reception pass.</summary>
public sealed class ReceptionPassBinding
{
    public Guid Id { get; }
    public int GymId { get; }
    public int StudentId { get; }
    public string AccountId { get; }
    public Guid MembershipRevision { get; }

    public ReceptionPassBinding(Guid id, int gymId, int studentId, string accountId, Guid membershipRevision)
    {
        Id = id;
        GymId = gymId;
        StudentId = studentId;
        AccountId = accountId;
        MembershipRevision = membershipRevision;
    }
}
