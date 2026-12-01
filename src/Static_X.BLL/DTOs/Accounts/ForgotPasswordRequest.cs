using System.ComponentModel.DataAnnotations;

namespace BLL.DTOs.Accounts;

/// <summary>Requests person-wide recovery by email without selecting a gym or granting access.</summary>
public sealed class ForgotPasswordRequest
{
    [Required, EmailAddress, MaxLength(256)]
    public string Email { get; init; } = string.Empty;
    [Range(1, int.MaxValue)]
    // Retained for HTTP compatibility only; a positive value never selects a credential.
    public int? GymId { get; init; }

    public ForgotPasswordRequest() { }
}
