namespace Entity;

/// <summary>Identifies the trainer and revision from the authenticated membership.</summary>
public sealed class TrainerStudentScope
{
    public TrainerStudentScope(string accountId, Guid revision)
    {
        AccountId = accountId;
        Revision = revision;
    }

    public string AccountId { get; }
    public Guid Revision { get; }
}
