namespace Static_X.API.Integrations;

/// <summary>Distinguishes provider acceptance from rejection and unknown acceptance; none means delivery.</summary>
public enum MetaWhatsAppOutboundOutcome
{
    Accepted,
    Rejected,
    Ambiguous
}
