namespace BLL.Exceptions;

/// <summary>Indicates that the new password does not satisfy the password policy while the recovery or activation link stays usable.</summary>
public sealed class PasswordRejectedException : Exception
{
    /// <summary>Represents the policy refusal for HTTP mapping.</summary>
    public PasswordRejectedException() : base("The new password does not satisfy the password policy.")
    {
    }
}
