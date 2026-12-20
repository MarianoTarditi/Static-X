namespace DAL.Repositories.Exceptions;

/// <summary>Signals that an administrator invitation email already belongs to a registered person.</summary>
public sealed class EmailAlreadyRegisteredException : InvalidOperationException
{
    /// <summary>Represents the refusal without exposing account details.</summary>
    public EmailAlreadyRegisteredException() : base("The email already belongs to a registered person.")
    {
    }
}
