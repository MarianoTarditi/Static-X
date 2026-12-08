using BLL.Services.Interfaces;
using Entity;
using BLL.DTOs.Classes;

namespace Static_X.API.Integrations;

/// <summary>Exercises exact-identity correlated dispatch only when explicitly constructed; never registered in production.</summary>
public sealed class MetaWhatsAppCorrelatedDispatchTransport : IClassWaitlistDispatchCorrelatedTransport
{
    private readonly MetaWhatsAppOutboundClient client;
    private readonly Func<string> credential;
    public ClassWaitlistDispatchSendingIdentity SendingIdentity { get; }

    public MetaWhatsAppCorrelatedDispatchTransport(string wabaId, MetaWhatsAppOutboundClient client, Func<string> credential)
    {
        this.client = client;
        this.credential = credential;
        SendingIdentity = new ClassWaitlistDispatchSendingIdentity(wabaId, client.SenderId);
    }

    public Task<(ClassWaitlistDispatchOutcome Outcome, string? MessageId)> DispatchAsync(string recipient, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("Correlated dispatch requires a durable attempt reference.");

    public async Task<(ClassWaitlistDispatchOutcome Outcome, string? MessageId)> DispatchAsync(string recipient, Guid attemptId,
        CancellationToken cancellationToken)
    {
        var result = await client.SendCorrelatedAsync(credential(), recipient, attemptId, cancellationToken);
        return result.Outcome switch
        {
            MetaWhatsAppOutboundOutcome.Accepted => (ClassWaitlistDispatchOutcome.Accepted, result.MessageId),
            MetaWhatsAppOutboundOutcome.Rejected => (ClassWaitlistDispatchOutcome.Rejected, null),
            _ => (ClassWaitlistDispatchOutcome.Ambiguous, null)
        };
    }
}
