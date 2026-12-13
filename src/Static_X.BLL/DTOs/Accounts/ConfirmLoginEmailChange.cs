namespace BLL.DTOs.Accounts;

/// <summary>Confirms ownership of the new mailbox using the code received there.</summary>
public sealed class ConfirmLoginEmailChange
{
    public string Code { get; init; } = string.Empty;
}
