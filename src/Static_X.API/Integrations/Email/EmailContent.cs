namespace Static_X.API.Integrations;

/// <summary>Parameters of one transactional email rendered through the shared Static-X layout.</summary>
public sealed class EmailContent
{
    /// <summary>Subject line shown in the inbox.</summary>
    public string Subject { get; }

    /// <summary>Hidden inbox preview text shown next to the subject.</summary>
    public string Preheader { get; }

    /// <summary>Main heading of the message.</summary>
    public string Title { get; }

    /// <summary>Optional recipient name used in the greeting; a generic greeting is used when absent.</summary>
    public string? RecipientName { get; }

    /// <summary>Body paragraphs shown above the call to action.</summary>
    public IReadOnlyList<string> Paragraphs { get; }

    /// <summary>Optional primary button label; requires <see cref="ActionUrl"/>.</summary>
    public string? ActionLabel { get; }

    /// <summary>Optional absolute http(s) destination of the primary button.</summary>
    public string? ActionUrl { get; }

    /// <summary>Optional verification code shown in a highlighted block instead of a button.</summary>
    public string? Code { get; }

    /// <summary>Optional closing paragraphs shown after the call to action or code.</summary>
    public IReadOnlyList<string> Closing { get; }

    /// <summary>Optional gym name shown in the footer.</summary>
    public string? GymName { get; }

    /// <summary>Creates validated email content; links must be absolute http(s) URLs.</summary>
    public EmailContent(string subject, string preheader, string title, IReadOnlyList<string> paragraphs,
        string? actionLabel = null, string? actionUrl = null, string? code = null, IReadOnlyList<string>? closing = null,
        string? recipientName = null, string? gymName = null)
    {
        if (actionUrl is not null && !IsSafeUrl(actionUrl))
            throw new ArgumentException("The action URL must be an absolute http or https URL.", nameof(actionUrl));
        if ((actionLabel is null) != (actionUrl is null))
            throw new ArgumentException("An action needs both a label and a URL.", nameof(actionLabel));
        Subject = subject;
        Preheader = preheader;
        Title = title;
        Paragraphs = paragraphs;
        ActionLabel = actionLabel;
        ActionUrl = actionUrl;
        Code = code;
        Closing = closing ?? Array.Empty<string>();
        RecipientName = string.IsNullOrWhiteSpace(recipientName) ? null : recipientName.Trim();
        GymName = string.IsNullOrWhiteSpace(gymName) ? null : gymName.Trim();
    }

    /// <summary>Accepts only absolute http and https URLs.</summary>
    private static bool IsSafeUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);
}
