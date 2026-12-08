using Entity;
using BLL.DTOs.Classes;

namespace BLL.Services.Interfaces;

/// <summary>Supplies an immutable sending identity and echoes only the durable opaque attempt reference.</summary>
public interface IClassWaitlistDispatchCorrelatedTransport : IClassWaitlistDispatchTransport
{
    ClassWaitlistDispatchSendingIdentity SendingIdentity { get; }
    Task<(ClassWaitlistDispatchOutcome Outcome, string? MessageId)> DispatchAsync(string recipient, Guid attemptId,
        CancellationToken cancellationToken);
}
