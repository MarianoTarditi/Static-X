namespace Static_X.API.Integrations;

/// <summary>Contains only an acceptance classification and the accepted provider message identifier.</summary>
public sealed class MetaWhatsAppOutboundResult
{
    public MetaWhatsAppOutboundOutcome Outcome { get; }
    public string? MessageId { get; }

    /// <summary>HTTP status code, present only for provider-unavailable outcomes; never carries provider error bodies.</summary>
    public int? StatusCode { get; }

    /// <summary>Restricts result creation to the client without exposing provider errors or contact data.</summary>
    internal MetaWhatsAppOutboundResult(MetaWhatsAppOutboundOutcome outcome, string? messageId = null, int? statusCode = null)
    {
        this.Outcome = outcome;
        this.MessageId = messageId;
        this.StatusCode = statusCode;
    }
}
