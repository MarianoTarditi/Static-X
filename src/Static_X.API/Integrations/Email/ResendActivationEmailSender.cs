using BLL.Interfaces;
using Resend;

namespace Static_X.API.Integrations;

public sealed class ResendActivationEmailSender(IResend resend) : IActivationEmailSender
{
    public async Task<bool> SendAsync(string idempotencyKey, string from, string to, string link,
        string? recipientName, string? gymName, CancellationToken cancellationToken)
    {
        var content = StaticXEmails.Activation(link, recipientName, gymName);
        var response = await resend.EmailSendAsync(idempotencyKey, new EmailMessage
        {
            From = from, To = to, Subject = content.Subject,
            HtmlBody = EmailLayout.RenderHtml(content), TextBody = EmailLayout.RenderText(content)
        }, cancellationToken);
        return response.Success;
    }
}
