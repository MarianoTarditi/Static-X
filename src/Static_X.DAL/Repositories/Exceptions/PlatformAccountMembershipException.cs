namespace DAL.Repositories.Exceptions;

/// <summary>Signals that a platform administrator was targeted for tenant membership, which platform accounts never hold.</summary>
public sealed class PlatformAccountMembershipException : InvalidOperationException
{
    /// <summary>Represents the refusal without exposing account details.</summary>
    public PlatformAccountMembershipException() : base("Platform administrators cannot hold tenant memberships.")
    {
    }
}
