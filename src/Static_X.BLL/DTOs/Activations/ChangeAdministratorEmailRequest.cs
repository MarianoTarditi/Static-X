namespace BLL.DTOs.Activations;

/// <summary>Operator-supplied replacement email for a pending initial gym administrator.</summary>
public sealed class ChangeAdministratorEmailRequest
{
    public string Email { get; init; }

    public ChangeAdministratorEmailRequest(string email)
    {
        Email = email;
    }
}
