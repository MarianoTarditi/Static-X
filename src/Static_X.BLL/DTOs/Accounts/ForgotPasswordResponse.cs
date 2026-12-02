namespace BLL.DTOs.Accounts;

/// <summary>Confirms request acceptance without disclosing account eligibility or delivery.</summary>
public sealed class ForgotPasswordResponse
{
    public string Message { get; }

    public ForgotPasswordResponse()
    {
        Message = "Si existe una cuenta que cumple los requisitos, se enviarán instrucciones para restablecer la contraseña.";
    }
}
