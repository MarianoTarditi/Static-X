using BLL.Services.Interfaces;
using Entity;

namespace Static_X.API.Integrations;

/// <summary>Maps the isolated T7 client into dispatch observations without registration or retry automation.</summary>
public sealed class MetaWhatsAppDispatchTransport : IClassWaitlistDispatchTransport
{
    private readonly MetaWhatsAppOutboundClient client;
    private readonly Func<string> credential;

    public MetaWhatsAppDispatchTransport(MetaWhatsAppOutboundClient client, Func<string> credential)
    {
        this.client = client;
        this.credential = credential;
    }

    public async Task<(ClassWaitlistDispatchOutcome Outcome, string? MessageId)> DispatchAsync(string recipient, CancellationToken cancellationToken)
    {
        var result = await client.SendAsync(credential(), recipient, cancellationToken);
        return result.Outcome switch
        {
            MetaWhatsAppOutboundOutcome.Accepted => (ClassWaitlistDispatchOutcome.Accepted, result.MessageId),
            MetaWhatsAppOutboundOutcome.Rejected => (ClassWaitlistDispatchOutcome.Rejected, null),
            _ => (ClassWaitlistDispatchOutcome.Ambiguous, null)
        };
    }
}
