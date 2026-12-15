using System.Globalization;
using System.Text.RegularExpressions;

namespace Static_X.API.Integrations;

/// <summary>Validated host-lifetime snapshot of the FeeReminderDelivery section; absent or disabled means no real delivery.</summary>
public sealed class FeeReminderDeliveryOptions
{
    public const string SectionName = "FeeReminderDelivery";

    /// <summary>Stores only values that already passed validation.</summary>
    private FeeReminderDeliveryOptions(string graphVersion, string templateName, string templateLanguage, string accessToken,
        IReadOnlyList<FeeReminderDeliverySender> senders)
    {
        GraphVersion = graphVersion;
        TemplateName = templateName;
        TemplateLanguage = templateLanguage;
        AccessToken = accessToken;
        Senders = senders;
    }

    public string GraphVersion { get; }
    public string TemplateName { get; }
    public string TemplateLanguage { get; }
    public string AccessToken { get; }
    public IReadOnlyList<FeeReminderDeliverySender> Senders { get; }

    /// <summary>Returns null unless explicitly enabled; enabled but incomplete configuration fails startup without echoing values.</summary>
    public static FeeReminderDeliveryOptions? Load(IConfiguration configuration)
    {
        var section = configuration.GetSection(SectionName);
        var enabledValue = section["Enabled"];
        if (string.IsNullOrEmpty(enabledValue)) return null;
        if (!bool.TryParse(enabledValue, out var enabled)) throw Invalid("Enabled");
        if (!enabled) return null;

        var graphVersion = Require(section, "GraphVersion", @"v[1-9][0-9]{0,2}\.0", 7);
        var templateName = Require(section, "TemplateName", "[a-z0-9_]{1,512}", 512);
        var templateLanguage = Require(section, "TemplateLanguage", "es(?:_[A-Z]{2})?", 5);
        var accessToken = section["AccessToken"];
        if (string.IsNullOrEmpty(accessToken) || accessToken.Length > 4096 || accessToken.Any(c => c < '!' || c > '~'))
            throw Invalid("AccessToken");

        // Status callbacks need the authenticated webhook; without it every accepted reminder would remain unverifiable.
        var webhook = configuration.GetSection("MetaWhatsApp");
        if (!bool.TryParse(webhook["Enabled"], out var webhookEnabled) || !webhookEnabled) throw InvalidDependency("MetaWhatsApp:Enabled");
        if (webhook["AppSecret"] is not { Length: <= 1024 } appSecret || string.IsNullOrWhiteSpace(appSecret)) throw InvalidDependency("MetaWhatsApp:AppSecret");
        if (webhook["VerifyToken"] is not { Length: <= 1024 } verifyToken || string.IsNullOrWhiteSpace(verifyToken)) throw InvalidDependency("MetaWhatsApp:VerifyToken");
        // Only configured sweep gyms are ever dispatched, so a sender outside that list would silently never send.
        var sweepGyms = configuration.GetSection("FeeReminderSimulations:GymIds").GetChildren()
            .Select(entry => int.TryParse(entry.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : 0).ToHashSet();

        var webhookRecipients = configuration.GetSection("MetaWhatsApp:Recipients").GetChildren()
            .Select(entry => (Waba: entry["WabaId"], Phone: entry["PhoneNumberId"], Gym: entry["GymId"])).ToArray();
        var senders = new List<FeeReminderDeliverySender>();
        foreach (var entry in section.GetSection("Senders").GetChildren())
        {
            if (senders.Count >= 256) throw Invalid("Senders");
            var waba = entry["WabaId"];
            var phone = entry["PhoneNumberId"];
            if (!ProviderId(waba) || !ProviderId(phone) ||
                !int.TryParse(entry["GymId"], NumberStyles.None, CultureInfo.InvariantCulture, out var gym) || gym <= 0 ||
                senders.Any(sender => sender.GymId == gym || sender.WabaId == waba && sender.PhoneNumberId == phone))
                throw Invalid("Senders");
            // Status callbacks are attributed by the webhook's configured pair, so the same pair must name the same gym there.
            if (!webhookRecipients.Any(recipient => recipient.Waba == waba && recipient.Phone == phone &&
                    recipient.Gym == gym.ToString(CultureInfo.InvariantCulture)))
                throw Invalid("Senders");
            if (!sweepGyms.Contains(gym)) throw InvalidDependency("FeeReminderSimulations:GymIds");
            senders.Add(new FeeReminderDeliverySender(gym, waba!, phone!));
        }
        if (senders.Count == 0) throw Invalid("Senders");
        return new FeeReminderDeliveryOptions(graphVersion, templateName, templateLanguage, accessToken, senders);
    }

    /// <summary>Reads a required setting that must fully match the expected shape.</summary>
    private static string Require(IConfigurationSection section, string key, string pattern, int maximumLength)
    {
        var value = section[key];
        if (string.IsNullOrEmpty(value) || value.Length > maximumLength ||
            !Regex.IsMatch(value, @"\A(?:" + pattern + @")\z", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)))
            throw Invalid(key);
        return value;
    }

    /// <summary>Accepts only digits-only provider identifiers of bounded length.</summary>
    private static bool ProviderId(string? value) => value is { Length: > 0 and <= 32 } && value.All(c => c is >= '0' and <= '9');

    /// <summary>Names only the configuration key, never the rejected value or credential.</summary>
    private static InvalidOperationException Invalid(string key) =>
        new($"{SectionName}:{key} is missing or invalid. Real reminder delivery cannot start.");

    /// <summary>Names only the required external configuration key, never its value or any credential.</summary>
    private static InvalidOperationException InvalidDependency(string key) =>
        new($"{key} is missing or invalid but is required when {SectionName}:Enabled is true. Real reminder delivery cannot start.");
}
