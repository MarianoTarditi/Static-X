using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Static_X.API.Integrations;

/// <summary>Sends isolated template requests without queue or delivery-state ownership.</summary>
public sealed class MetaWhatsAppOutboundClient : IDisposable
{
    private const int MaximumResponseBytes = 16384;
    private readonly HttpClient client;
    private readonly Uri endpoint;
    private readonly string templateName;
    private readonly string languageCode;
    private readonly TimeSpan timeout;
    public string SenderId { get; }

    /// <summary>Owns a dedicated transport; callers must not reuse or mutate it after ownership transfer.</summary>
    /// <remarks>Use a fresh HttpClientHandler. Subclasses are only for nonforwarding local fakes, never custom network transports.</remarks>
    public MetaWhatsAppOutboundClient(string version, string senderId, string templateName, string languageCode,
        HttpClientHandler transport, TimeSpan? timeout = null)
    {
        ArgumentNullException.ThrowIfNull(transport);
        Validate(version, @"v[1-9][0-9]{0,2}\.0", 7, nameof(version));
        Validate(senderId, "[0-9]{1,32}", 32, nameof(senderId));
        Validate(templateName, "[a-z0-9_]{1,512}", 512, nameof(templateName));
        Validate(languageCode, "es(?:_[A-Z]{2})?", 5, nameof(languageCode));
        this.timeout = timeout ?? TimeSpan.FromSeconds(10);
        if (this.timeout <= TimeSpan.Zero || this.timeout > TimeSpan.FromSeconds(30))
            throw new ArgumentOutOfRangeException(nameof(timeout), "The request budget must be positive and at most 30 seconds.");

        // No caller-controlled origin, redirect, proxy, cookie, or ambient credential propagation.
        transport.AllowAutoRedirect = false;
        transport.UseCookies = false;
        transport.UseProxy = false;
        transport.Credentials = null;
        transport.MaxResponseHeadersLength = 16;
        this.client = new HttpClient(transport, disposeHandler: true) { Timeout = Timeout.InfiniteTimeSpan };
        this.endpoint = new Uri($"https://graph.facebook.com/{version}/{senderId}/messages");
        this.templateName = templateName;
        this.languageCode = languageCode;
        SenderId = senderId;
    }

    /// <summary>Attempts one static approved Spanish template request; credentials and recipient exist only in this invocation.</summary>
    /// <remarks>Caller cancellation propagates and does not prove rejection after sending. No outcome proves delivery or permits blind retry.</remarks>
    public Task<MetaWhatsAppOutboundResult> SendAsync(string accessToken, string recipient,
        CancellationToken cancellationToken = default) => SendCoreAsync(accessToken, recipient, null, false, cancellationToken);

    /// <summary>Sends only the opaque precommitted attempt reference as provider callback data, never personal identifiers.</summary>
    public Task<MetaWhatsAppOutboundResult> SendCorrelatedAsync(string accessToken, string recipient, Guid attemptId,
        CancellationToken cancellationToken)
    {
        if (attemptId == Guid.Empty) throw new ArgumentException("A durable attempt reference is required.", nameof(attemptId));
        return SendCoreAsync(accessToken, recipient, attemptId.ToString("N"), false, cancellationToken);
    }

    /// <summary>Sends a fee reminder whose callback data is the prefixed opaque attempt reference, never personal identifiers.</summary>
    /// <remarks>Unlike waitlist sends, 401, 403 and 429 are reported as ProviderUnavailable because Meta accepted nothing.</remarks>
    public Task<MetaWhatsAppOutboundResult> SendFeeReminderAsync(string accessToken, string recipient, Guid deliveryReference,
        CancellationToken cancellationToken)
    {
        if (deliveryReference == Guid.Empty)
            throw new ArgumentException("A durable attempt reference is required.", nameof(deliveryReference));
        return SendCoreAsync(accessToken, recipient, FeeReminderCallbackReference.Format(deliveryReference), true, cancellationToken);
    }

    /// <summary>Preserves the bounded isolated request behavior for both legacy and explicitly correlated invocations.</summary>
    private async Task<MetaWhatsAppOutboundResult> SendCoreAsync(string accessToken, string recipient, string? callbackData,
        bool reportProviderUnavailable, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(accessToken) || accessToken.Length > 4096 || accessToken.Any(c => c < '!' || c > '~'))
            throw new ArgumentException("A valid external bearer credential is required.", nameof(accessToken));
        Validate(recipient, @"\+[1-9][0-9]{1,14}", 16, nameof(recipient));
        cancellationToken.ThrowIfCancellationRequested();

        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budget.CancelAfter(timeout);
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        var payload = new Dictionary<string, object>
        {
            ["messaging_product"] = "whatsapp",
            ["to"] = recipient[1..],
            ["type"] = "template",
            ["template"] = new { name = templateName, language = new { code = languageCode } }
        };
        if (callbackData is not null) payload["biz_opaque_callback_data"] = callbackData;
        request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, budget.Token);
            var status = (int)response.StatusCode;
            // Fee reminders only: authentication, authorization and throttling refusals prove Meta accepted nothing.
            if (reportProviderUnavailable && status is 401 or 403 or 429)
                return new MetaWhatsAppOutboundResult(MetaWhatsAppOutboundOutcome.ProviderUnavailable, statusCode: status);
            if (status is >= 400 and < 500 && status != 408)
                return new MetaWhatsAppOutboundResult(MetaWhatsAppOutboundOutcome.Rejected);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > MaximumResponseBytes)
                return new MetaWhatsAppOutboundResult(MetaWhatsAppOutboundOutcome.Ambiguous);

            // Read at most limit + 1, even without Content-Length; the same budget covers headers and body.
            await using var stream = await response.Content.ReadAsStreamAsync(budget.Token);
            var buffer = new byte[MaximumResponseBytes + 1];
            var count = 0;
            while (count < buffer.Length)
            {
                var read = await stream.ReadAsync(buffer.AsMemory(count), budget.Token);
                if (read == 0) break;
                count += read;
            }
            budget.Token.ThrowIfCancellationRequested();
            if (count > MaximumResponseBytes)
                return new MetaWhatsAppOutboundResult(MetaWhatsAppOutboundOutcome.Ambiguous);

            using var document = JsonDocument.Parse(buffer.AsMemory(0, count), new JsonDocumentOptions { MaxDepth = 16 });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || HasDuplicateProperties(root) || root.TryGetProperty("error", out _) ||
                !root.TryGetProperty("messages", out var messages) || messages.ValueKind != JsonValueKind.Array ||
                messages.GetArrayLength() != 1 || messages[0].ValueKind != JsonValueKind.Object ||
                !messages[0].TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String)
                return new MetaWhatsAppOutboundResult(MetaWhatsAppOutboundOutcome.Ambiguous);

            var messageId = id.GetString();
            if (string.IsNullOrEmpty(messageId) || messageId.Length > 512 || messageId.Any(c => c < '!' || c > '~'))
                return new MetaWhatsAppOutboundResult(MetaWhatsAppOutboundOutcome.Ambiguous);
            return new MetaWhatsAppOutboundResult(MetaWhatsAppOutboundOutcome.Accepted, messageId);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (OperationCanceledException) { return new MetaWhatsAppOutboundResult(MetaWhatsAppOutboundOutcome.Ambiguous); }
        catch (HttpRequestException) { return new MetaWhatsAppOutboundResult(MetaWhatsAppOutboundOutcome.Ambiguous); }
        catch (IOException) { return new MetaWhatsAppOutboundResult(MetaWhatsAppOutboundOutcome.Ambiguous); }
        catch (JsonException) { return new MetaWhatsAppOutboundResult(MetaWhatsAppOutboundOutcome.Ambiguous); }
    }

    /// <summary>Rejects unsafe path segments and unsupported local input shapes without echoing their values.</summary>
    private static void Validate(string value, string pattern, int maximumLength, string parameterName)
    {
        if (string.IsNullOrEmpty(value) || value.Length > maximumLength ||
            !Regex.IsMatch(value, @"\A(?:" + pattern + @")\z", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)))
            throw new ArgumentException("Invalid outbound template input.", parameterName);
    }

    /// <summary>Rejects conflicting JSON interpretations anywhere in the bounded provider envelope.</summary>
    private static bool HasDuplicateProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
                if (!names.Add(property.Name) || HasDuplicateProperties(property.Value)) return true;
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (var item in element.EnumerateArray())
                if (HasDuplicateProperties(item)) return true;
        return false;
    }

    /// <summary>Releases the owned client and transport without retaining request credentials or contacts.</summary>
    public void Dispose() => client.Dispose();
}
