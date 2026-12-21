using BLL.Interfaces;
using Resend;

namespace Static_X.API.Integrations;

public sealed class ResendLoginEmailChangeSender : ILoginEmailChangeSender
{
    private readonly IResend resend;
    private readonly IConfiguration configuration;

    public ResendLoginEmailChangeSender(IResend resend, IConfiguration configuration)
    {
        this.resend = resend;
        this.configuration = configuration;
    }

    public async Task<bool> SendAsync(string recipient, string code, string? recipientName, CancellationToken ct)
    {
        var from = configuration["Resend:FromAddress"]?.Trim();
        if (string.IsNullOrWhiteSpace(configuration["Resend:ApiKey"]) || !System.Net.Mail.MailAddress.TryCreate(from, out var sender) ||
            sender.Address != from) return false;
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(TimeSpan.FromSeconds(10));
        var content = StaticXEmails.LoginEmailChange(code, recipientName);
        var message = new EmailMessage
        {
            From = from, To = recipient, Subject = content.Subject,
            HtmlBody = EmailLayout.RenderHtml(content), TextBody = EmailLayout.RenderText(content)
        };
        return (await resend.EmailSendAsync("login-email-change/" + Guid.NewGuid().ToString("N"), message, budget.Token)).Success;
    }
}
