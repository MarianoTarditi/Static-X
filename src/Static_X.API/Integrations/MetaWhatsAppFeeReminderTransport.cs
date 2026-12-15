using BLL.DTOs.Payments;
using BLL.Services.Interfaces;
using Entity;
using Microsoft.Extensions.Logging.Abstractions;

namespace Static_X.API.Integrations;

/// <summary>Sends the approved fee reminder template through Meta from each gym's configured sender; never retries.</summary>
public sealed class MetaWhatsAppFeeReminderTransport : IFeeReminderDeliveryTransport, IDisposable
{
    private readonly Dictionary<int, (FeeReminderSendingIdentity Identity, MetaWhatsAppOutboundClient Client)> senders = new();
    private readonly string accessToken;
    private readonly ILogger logger;

    /// <summary>Uses a fresh dedicated network handler per sender.</summary>
    public MetaWhatsAppFeeReminderTransport(FeeReminderDeliveryOptions options, ILogger<MetaWhatsAppFeeReminderTransport> logger)
        : this(options, () => new HttpClientHandler(), logger)
    {
    }

    /// <summary>Accepts a handler factory so tests can supply nonforwarding fakes; each client owns its handler.</summary>
    public MetaWhatsAppFeeReminderTransport(FeeReminderDeliveryOptions options, Func<HttpClientHandler> handlers, ILogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(handlers);
        this.accessToken = options.AccessToken;
        this.logger = logger ?? NullLogger.Instance;
        foreach (var sender in options.Senders)
            senders.Add(sender.GymId, (new FeeReminderSendingIdentity(sender.WabaId, sender.PhoneNumberId),
                new MetaWhatsAppOutboundClient(options.GraphVersion, sender.PhoneNumberId, options.TemplateName, options.TemplateLanguage,
                    handlers())));
    }

    /// <summary>Returns the configured sending pair for the gym, or null when the gym has no real sender.</summary>
    public FeeReminderSendingIdentity? SendingIdentityFor(int gymId) => senders.TryGetValue(gymId, out var sender) ? sender.Identity : null;

    /// <summary>Makes one template request carrying only the prefixed attempt reference as callback data.</summary>
    public async Task<(FeeReminderDeliveryOutcome Outcome, string? MessageId)> SendAsync(int gymId, string recipient,
        Guid deliveryReference, CancellationToken cancellationToken)
    {
        if (!senders.TryGetValue(gymId, out var sender))
            throw new InvalidOperationException("The gym has no configured reminder sender.");
        var result = await sender.Client.SendFeeReminderAsync(accessToken, recipient, deliveryReference, cancellationToken);
        if (result.Outcome == MetaWhatsAppOutboundOutcome.ProviderUnavailable)
        {
            // Only the gym and a coarse status category are logged; never the credential, recipient or provider body.
            logger.LogWarning("Fee reminder provider unavailable for gym {GymId} ({StatusCategory}); the batch is paused until the next sweep.",
                gymId, result.StatusCode == 429 ? "throttled" : "unauthorized");
            return (FeeReminderDeliveryOutcome.ProviderUnavailable, null);
        }
        return result.Outcome switch
        {
            MetaWhatsAppOutboundOutcome.Accepted => (FeeReminderDeliveryOutcome.Accepted, result.MessageId),
            MetaWhatsAppOutboundOutcome.Rejected => (FeeReminderDeliveryOutcome.Rejected, null),
            _ => (FeeReminderDeliveryOutcome.Ambiguous, null)
        };
    }

    /// <summary>Releases every owned client and handler.</summary>
    public void Dispose()
    {
        foreach (var sender in senders.Values) sender.Client.Dispose();
    }
}
