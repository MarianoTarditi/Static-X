using Entity;

namespace BLL.Exceptions;

/// <summary>Signals that a guarded access change was refused by a security rule, such as a self-change or the last administrator.</summary>
public sealed class AccessChangeRejectedException : InvalidOperationException
{
    /// <summary>The rule that refused the change.</summary>
    public AccessChangeOutcome Reason { get; }

    /// <summary>Represents the refusal with its stable reason and no account details.</summary>
    public AccessChangeRejectedException(AccessChangeOutcome reason) : base($"The access change was refused: {reason}.")
    {
        Reason = reason;
    }
}
