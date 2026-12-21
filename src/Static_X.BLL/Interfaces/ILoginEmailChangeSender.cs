namespace BLL.Interfaces;

public interface ILoginEmailChangeSender
{
    Task<bool> SendAsync(string recipient, string code, string? recipientName, CancellationToken ct);
}
