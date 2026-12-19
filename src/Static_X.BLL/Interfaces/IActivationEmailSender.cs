namespace BLL.Interfaces;

public interface IActivationEmailSender
{
    Task<bool> SendAsync(string idempotencyKey, string from, string to, string link,
        string? recipientName, string? gymName, CancellationToken cancellationToken);
}
