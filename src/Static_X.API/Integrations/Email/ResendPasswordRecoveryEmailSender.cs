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

    public async Task<bool> SendAsync(string idempotencyKey, string from, string to, string link, string? recipientName, CancellationToken cancellationToken)
    {
        var content = StaticXEmails.PasswordRecovery(link, recipientName);
        var response = await resend.EmailSendAsync(idempotencyKey, new EmailMessage
        {
            From = from, To = to, Subject = content.Subject,
            HtmlBody = EmailLayout.RenderHtml(content), TextBody = EmailLayout.RenderText(content)
        }, cancellationToken);
        return response.Success;
    }
}
