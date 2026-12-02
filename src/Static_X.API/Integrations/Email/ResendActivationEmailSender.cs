using BLL.Interfaces;
using Resend;

namespace Static_X.API.Integrations;

public sealed class ResendActivationEmailSender(IResend resend) : IActivationEmailSender
{
    public async Task<bool> SendAsync(string idempotencyKey, string from, string to, string link,
        CancellationToken cancellationToken)
    {
        var response = await resend.EmailSendAsync(idempotencyKey, new EmailMessage
        {
            From = from, To = to, Subject = "Activar su cuenta de Static-X",
            TextBody = "Abra este enlace para establecer su contraseña: " + link
        }, cancellationToken);
        return response.Success;
    }
}
