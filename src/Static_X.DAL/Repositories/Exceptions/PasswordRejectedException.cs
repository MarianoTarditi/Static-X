using Microsoft.AspNetCore.Identity;

namespace DAL.Repositories.Exceptions;

/// <summary>Indicates that a valid credential operation was refused only because the new password breaks the configured policy.</summary>
public sealed class PasswordRejectedException : Exception
{
    private static readonly HashSet<string> PolicyCodes = new(StringComparer.Ordinal)
    {
        nameof(IdentityErrorDescriber.PasswordTooShort),
        nameof(IdentityErrorDescriber.PasswordRequiresUniqueChars),
        nameof(IdentityErrorDescriber.PasswordRequiresNonAlphanumeric),
        nameof(IdentityErrorDescriber.PasswordRequiresDigit),
        nameof(IdentityErrorDescriber.PasswordRequiresLower),
        nameof(IdentityErrorDescriber.PasswordRequiresUpper),
    };

    /// <summary>Represents the policy refusal without exposing provider details.</summary>
    public PasswordRejectedException() : base("The new password does not satisfy the password policy.")
    {
    }

    /// <summary>Returns true when every Identity error is a password-policy error, so the token or invitation itself was valid.</summary>
    public static bool IsPolicyOnly(IdentityResult result) =>
        !result.Succeeded && result.Errors.Any() && result.Errors.All(error => PolicyCodes.Contains(error.Code));
}
