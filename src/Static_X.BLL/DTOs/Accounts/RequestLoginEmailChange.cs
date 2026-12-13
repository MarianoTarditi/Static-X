namespace BLL.DTOs.Accounts;

/// <summary>Requests mailbox verification using the current account password.</summary>
public sealed class RequestLoginEmailChange
{
    public string NewEmail { get; init; } = string.Empty;
    public string CurrentPassword { get; init; } = string.Empty;
}
