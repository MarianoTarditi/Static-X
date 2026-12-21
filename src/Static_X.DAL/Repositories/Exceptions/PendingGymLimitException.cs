namespace DAL.Repositories.Exceptions;

/// <summary>Signals that a person already owns the maximum number of self-created gyms still pending first enablement.</summary>
public sealed class PendingGymLimitException : InvalidOperationException
{
    /// <summary>Represents the refusal without exposing account details.</summary>
    public PendingGymLimitException() : base("Too many self-created gyms are pending first enablement.")
    {
    }
}
