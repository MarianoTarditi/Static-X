using BLL.Interfaces;
using Resend;

namespace Static_X.API.Integrations;

public sealed class ResendPasswordRecoveryEmailSender : IPasswordRecoveryEmailSender
{
    private readonly IResend resend;

    public ResendPasswordRecoveryEmailSender(IResend resend)
    {
        this.resend = resend;
    }

    public async Task<bool> SendAsync(string idempotencyKey, string from, string to, string link, CancellationToken cancellationToken)
    {
        var response = await resend.EmailSendAsync(idempotencyKey, new EmailMessage
        {
            From = from, To = to, Subject = "Restablecer su contraseña de Static-X",
            TextBody = "Abra este enlace para restablecer su contraseña. Vence en 30 minutos: " + link
        }, cancellationToken);
        return response.Success;
    }
}
