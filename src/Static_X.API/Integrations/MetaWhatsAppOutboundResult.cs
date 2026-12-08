namespace Static_X.API.Integrations;

/// <summary>Contains only an acceptance classification and the accepted provider message identifier.</summary>
public sealed class MetaWhatsAppOutboundResult
{
    public MetaWhatsAppOutboundOutcome Outcome { get; }
    public string? MessageId { get; }

    /// <summary>Restricts result creation to the client without exposing provider errors or contact data.</summary>
    internal MetaWhatsAppOutboundResult(MetaWhatsAppOutboundOutcome outcome, string? messageId = null)
    {
        this.Outcome = outcome;
        this.MessageId = messageId;
    }
}
