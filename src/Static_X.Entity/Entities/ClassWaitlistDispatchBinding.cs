namespace Entity;

/// <summary>Contains transient exact consent evidence, never a recoverable phone number.</summary>
public sealed class ClassWaitlistDispatchBinding
{
    public int GymId { get; }
    public Guid OfferId { get; }
    public int StudentId { get; }
    public string AccountId { get; }
    public Guid MembershipRevision { get; }
    public string SenderDigest { get; }

    public ClassWaitlistDispatchBinding(int gymId, Guid offerId, int studentId, string accountId,
        Guid membershipRevision, string senderDigest)
    {
        this.GymId = gymId;
        this.OfferId = offerId;
        this.StudentId = studentId;
        this.AccountId = accountId;
        this.MembershipRevision = membershipRevision;
        this.SenderDigest = senderDigest;
    }
}
