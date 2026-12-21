using BLL.Interfaces;
using BLL.Services.Interfaces;
using DAL.Repositories.Interfaces;
using Microsoft.AspNetCore.DataProtection;

namespace BLL;

/// <summary>Coordinates pending invitation delivery attempts and records provider acceptance or retry.</summary>
public sealed class ActivationDispatcher : IActivationDispatcher
{
    private readonly IActivationDeliveryRepository repository;
    private readonly IDataProtectionProvider protection;
    private readonly IConfiguration configuration;
    private readonly TimeProvider clock;
    private readonly IActivationEmailSender senderClient;

    /// <summary>Receives persistence, protection and the email provider subject to required configuration.</summary>
    public ActivationDispatcher(IActivationDeliveryRepository repository, IDataProtectionProvider protection,
        IConfiguration configuration, TimeProvider clock, IActivationEmailSender senderClient)
    {
        this.repository = repository;
        this.protection = protection;
        this.configuration = configuration;
        this.clock = clock;
        this.senderClient = senderClient;
    }

    /// <summary>Validates configuration, leases a delivery, checks eligibility and attempts delivery with a stable idempotency key.</summary>
    public async Task<bool> DispatchOneAsync(CancellationToken cancellationToken = default)
    {
        var ring = configuration["Activation:KeyRingPath"];
        var apiKey = configuration["Resend:ApiKey"];
        var sender = configuration["Resend:FromAddress"];
        var frontend = configuration["Activation:FrontendUrl"];
        if (string.IsNullOrWhiteSpace(ring) || !Path.IsPathFullyQualified(ring) || !Directory.Exists(ring) ||
            string.IsNullOrWhiteSpace(apiKey) || !apiKey.StartsWith("re_", StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(sender) || !System.Net.Mail.MailAddress.TryCreate(sender, out var from) || from.Address != sender ||
            !Uri.TryCreate(frontend, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
            !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
            throw new InvalidOperationException("Activation delivery configuration is incomplete or unsafe.");

        var delivery = await repository.LeaseDueAsync(clock.GetUtcNow(), cancellationToken);
        if (delivery is null)
            return false;
        // Do not log the decrypted secret, the URL, provider exceptions, or recipient addresses.
        var token = protection.CreateProtector("Static-X.ActivationDelivery.v1", delivery.InvitationId.ToString("N"))
            .Unprotect(delivery.ProtectedToken);
        if (!await repository.IsCurrentAsync(delivery, clock.GetUtcNow(), cancellationToken))
            return true;
        var link = uri.AbsoluteUri + "#activation=" + Uri.EscapeDataString(token);
        var accepted = false;
        try
        {
            accepted = await senderClient.SendAsync("activation/" + delivery.OutboxEntryId.ToString("N"),
                sender ?? string.Empty, delivery.RecipientEmail, link, delivery.RecipientName, delivery.GymName, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception) { /* Unknown acceptance: retry with the same provider idempotency key. */ }
        await repository.CompleteAsync(delivery, clock.GetUtcNow(), accepted, cancellationToken);
        return true;
    }
}
