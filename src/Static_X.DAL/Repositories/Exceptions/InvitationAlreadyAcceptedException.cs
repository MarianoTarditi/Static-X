namespace DAL.Repositories.Exceptions;

/// <summary>Signals that a pending administrator invitation was already accepted.</summary>
public sealed class InvitationAlreadyAcceptedException : InvalidOperationException
{
    /// <summary>Represents the refusal without exposing account details.</summary>
    public InvitationAlreadyAcceptedException() : base("The invitation was already accepted.")
    {
    }
}
