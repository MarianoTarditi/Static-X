using Entity;

namespace BLL.Services.Interfaces;

/// <summary>Attempts one request without retrying or retaining the invocation recipient.</summary>
public interface IClassWaitlistDispatchTransport
{
    Task<(ClassWaitlistDispatchOutcome Outcome, string? MessageId)> DispatchAsync(string recipient, CancellationToken cancellationToken);
}
