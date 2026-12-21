namespace DAL.Repositories.Exceptions;

/// <summary>Signals that the person was removed from every gym that could admit them.</summary>
public sealed class AccountUnenrolledException : InvalidOperationException
{
    /// <summary>Represents the refusal without exposing account details.</summary>
    public AccountUnenrolledException() : base("The account was unenrolled from its gyms.")
    {
    }
}
