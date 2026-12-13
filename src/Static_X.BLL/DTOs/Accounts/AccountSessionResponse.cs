namespace BLL.DTOs.Accounts;

/// <summary>Describes one active login session without exposing authentication material.</summary>
public sealed class AccountSessionResponse
{
    public AccountSessionResponse(Guid id, DateTimeOffset createdAt, DateTimeOffset expiresAt, bool isCurrent)
    {
        Id = id;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
        IsCurrent = isCurrent;
    }

    public Guid Id { get; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset ExpiresAt { get; }
    public bool IsCurrent { get; }
}
