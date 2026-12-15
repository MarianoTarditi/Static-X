using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BLL.DTOs.Classes;
using BLL.DTOs.Payments;
using BLL.Services.Interfaces;

namespace Static_X.API.Integrations;

/// <summary>Authenticates bounded inbound envelopes and resolves recipients from a fixed external configuration.</summary>
public sealed class MetaWhatsAppWebhook
{
    public const int MaximumBodyBytes = 65536;
    private readonly IServiceScopeFactory scopes;
    private readonly Dictionary<(string Waba, string Phone), int> recipients = new();
    private readonly byte[] secret = [];
    private readonly byte[] verifyTokenDigest = [];
    public bool Enabled { get; }

    public MetaWhatsAppWebhook(IConfiguration configuration, IServiceScopeFactory scopes)
    {
        this.scopes = scopes;
        var section = configuration.GetSection("MetaWhatsApp");
        if (!bool.TryParse(section["Enabled"], out var enabled) || !enabled) return;
        var appSecret = section["AppSecret"];
        var verifyToken = section["VerifyToken"];
        if (string.IsNullOrWhiteSpace(appSecret) || appSecret.Length > 1024 ||
            string.IsNullOrWhiteSpace(verifyToken) || verifyToken.Length > 1024) return;
        foreach (var recipient in section.GetSection("Recipients").GetChildren())
        {
            var waba = recipient["WabaId"];
            var phone = recipient["PhoneNumberId"];
            if (recipients.Count >= 256 || !ProviderId(waba) || !ProviderId(phone) ||
                !int.TryParse(recipient["GymId"], NumberStyles.None, CultureInfo.InvariantCulture, out var gym) || gym <= 0 ||
                !recipients.TryAdd((waba!, phone!), gym)) return;
        }
        if (recipients.Count == 0) return;
        secret = Encoding.UTF8.GetBytes(appSecret);
        verifyTokenDigest = SHA256.HashData(Encoding.UTF8.GetBytes(verifyToken));
        Enabled = true;
    }

    public bool VerifySubscription(string? mode, string? token, string? challenge) => Enabled && mode == "subscribe" &&
        token is { Length: > 0 and <= 1024 } && challenge is { Length: > 0 and <= 256 } &&
        challenge.All(c => c is >= '0' and <= '9') &&
        CryptographicOperations.FixedTimeEquals(verifyTokenDigest, SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public bool Authenticate(byte[] body, string? signature)
    {
        if (!Enabled || signature is not { Length: 71 } || !signature.StartsWith("sha256=", StringComparison.Ordinal) ||
            !signature[7..].All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F')) return false;
        return CryptographicOperations.FixedTimeEquals(HMACSHA256.HashData(secret, body), Convert.FromHexString(signature[7..]));
    }

    /// <summary>Validates the entire authenticated envelope before any one-use challenge can be consumed.</summary>
    public async Task<bool> ProcessAsync(byte[] body, CancellationToken cancellationToken)
    {
        List<(int Gym, string Sender, string Challenge)> candidates;
        var statuses = new List<(int Gym, ClassWaitlistDispatchStatusRequest Proof)>();
        var reminderStatuses = new List<(int Gym, FeeReminderDeliveryStatusRequest Proof)>();
        if (body.Length > MaximumBodyBytes) return false;
        try { candidates = Parse(body, statuses, reminderStatuses); }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException) { return false; }
        if (candidates.Count == 0 && statuses.Count == 0 && reminderStatuses.Count == 0) return true;
        await using var scope = scopes.CreateAsyncScope();
        if (candidates.Count != 0)
        {
            foreach (var candidate in candidates)
            {
                if (candidate.Challenge.StartsWith(FeeReminderChallengeResponse.Prefix, StringComparison.Ordinal))
                    _ = await scope.ServiceProvider.GetRequiredService<IPaymentService>().VerifyFeeReminderAsync(candidate.Gym, candidate.Sender,
                        candidate.Challenge[FeeReminderChallengeResponse.Prefix.Length..], cancellationToken);
                else
                    _ = await scope.ServiceProvider.GetRequiredService<IWaitlistWhatsAppVerifier>().VerifyAsync(candidate.Gym,
                        new WaitlistWhatsAppInboundProof(candidate.Sender, candidate.Challenge), cancellationToken);
            }
        }
        // No production status service registration: only explicit synthetic composition may consume this evidence.
        var statusService = scope.ServiceProvider.GetService<IClassWaitlistDispatchStatusService>();
        if (statusService is not null)
            foreach (var status in statuses)
                _ = await statusService.RecordAsync(status.Gym, status.Proof, cancellationToken);
        // Reminder evidence is matched only to fenced real dispatches; it never authorizes a resend.
        if (reminderStatuses.Count != 0)
        {
            var payments = scope.ServiceProvider.GetRequiredService<IPaymentService>();
            foreach (var status in reminderStatuses)
                _ = await payments.RecordReminderDeliveryStatusAsync(status.Gym, status.Proof, cancellationToken);
        }
        return true;
    }

    private List<(int Gym, string Sender, string Challenge)> Parse(byte[] body,
        List<(int Gym, ClassWaitlistDispatchStatusRequest Proof)> statuses,
        List<(int Gym, FeeReminderDeliveryStatusRequest Proof)> reminderStatuses)
    {
        using var document = JsonDocument.Parse(body, new JsonDocumentOptions { MaxDepth = 16 });
        RejectDuplicateProperties(document.RootElement);
        var candidates = new List<(int Gym, string Sender, string Challenge)>();
        var root = document.RootElement;
        RequireObject(root);
        if (Text(root, "object") != "whatsapp_business_account") return candidates;
        var budget = 256;
        foreach (var entry in Array(root, "entry"))
        {
            Spend(ref budget);
            RequireObject(entry);
            var waba = Text(entry, "id");
            if (!ProviderId(waba)) throw new JsonException();
            foreach (var change in Array(entry, "changes"))
            {
                Spend(ref budget);
                RequireObject(change);
                if (Text(change, "field") != "messages") continue;
                var value = change.GetProperty("value");
                RequireObject(value);
                var metadata = value.GetProperty("metadata");
                RequireObject(metadata);
                var phone = Text(metadata, "phone_number_id");
                if (!ProviderId(phone)) throw new JsonException();
                if (value.TryGetProperty("statuses", out var notifications))
                {
                    if (notifications.ValueKind != JsonValueKind.Array) throw new JsonException();
                    foreach (var notification in notifications.EnumerateArray())
                    {
                        Spend(ref budget);
                        RequireObject(notification);
                        // Uncorrelated and unsupported status events are acknowledged but provide no delivery proof.
                        if (!notification.TryGetProperty("biz_opaque_callback_data", out var reference)) continue;
                        var opaque = reference.GetString();
                        var isReminder = FeeReminderCallbackReference.TryParse(opaque, out var deliveryReference);
                        var attempt = Guid.Empty;
                        if (!isReminder && (opaque is not { Length: 32 } || !Guid.TryParseExact(opaque, "N", out attempt) ||
                            attempt == Guid.Empty || opaque != attempt.ToString("N"))) continue;
                        var id = Text(notification, "id");
                        var status = Text(notification, "status");
                        if (id is not { Length: > 0 and <= 512 } || id.Any(c => c < '!' || c > '~') ||
                            status is not ("sent" or "delivered" or "read" or "failed")) continue;
                        if (recipients.TryGetValue((waba!, phone!), out var statusGym))
                        {
                            if (isReminder)
                                reminderStatuses.Add((statusGym, new FeeReminderDeliveryStatusRequest(deliveryReference, waba!, phone!, id, status)));
                            else
                                statuses.Add((statusGym, new ClassWaitlistDispatchStatusRequest(attempt, waba!, phone!, id, status)));
                        }
                    }
                }
                if (!value.TryGetProperty("messages", out var messages)) continue;
                if (messages.ValueKind != JsonValueKind.Array) throw new JsonException();
                foreach (var message in messages.EnumerateArray())
                {
                    Spend(ref budget);
                    RequireObject(message);
                    if (Text(message, "type") != "text") continue;
                    var sender = Text(message, "from");
                    var text = message.GetProperty("text");
                    RequireObject(text);
                    var challenge = Text(text, "body");
                    var code = challenge?.StartsWith(FeeReminderChallengeResponse.Prefix, StringComparison.Ordinal) == true
                        ? challenge[FeeReminderChallengeResponse.Prefix.Length..] : challenge;
                    // Meta's sender is digits without '+'. No contact/profile/client scope fields confer authority.
                    if (sender is not { Length: >= 2 and <= 15 } || sender[0] == '0' || !sender.All(c => c is >= '0' and <= '9') ||
                        code is not { Length: 64 } || !code.All(c => c is >= '0' and <= '9' or >= 'A' and <= 'F')) continue;
                    if (recipients.TryGetValue((waba!, phone!), out var gym)) candidates.Add((gym, "+" + sender, challenge!));
                }
            }
        }
        return candidates;
    }

    private static bool ProviderId(string? value) => value is { Length: > 0 and <= 32 } && value.All(c => c is >= '0' and <= '9');
    private static void RequireObject(JsonElement value) { if (value.ValueKind != JsonValueKind.Object) throw new JsonException(); }
    private static string? Text(JsonElement value, string name) => value.GetProperty(name).GetString();
    private static JsonElement.ArrayEnumerator Array(JsonElement value, string name) => value.GetProperty(name).EnumerateArray();
    private static void Spend(ref int budget) { if (--budget < 0) throw new JsonException(); }

    private static void RejectDuplicateProperties(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in value.EnumerateObject())
            {
                if (!names.Add(property.Name)) throw new JsonException();
                RejectDuplicateProperties(property.Value);
            }
        }
        else if (value.ValueKind == JsonValueKind.Array)
            foreach (var item in value.EnumerateArray()) RejectDuplicateProperties(item);
    }
}
