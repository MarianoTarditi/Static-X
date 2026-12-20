namespace BLL.DTOs.Reception;

/// <summary>Reception DNI check-in verdict: a machine reason code, a safe Spanish message and the first name only on admission.</summary>
public sealed class ReceptionDniResponse
{
    /// <summary>Creates the verdict without any DNI or lookup value.</summary>
    public ReceptionDniResponse(bool admitted, string reason, string message, string? firstName = null)
    {
        Admitted = admitted;
        Reason = reason;
        Message = message;
        FirstName = firstName;
    }

    /// <summary>Whether the person was admitted.</summary>
    public bool Admitted { get; }
    /// <summary>English machine code: InvalidDni, DniNotFound or a persisted reception reason.</summary>
    public string Reason { get; }
    /// <summary>Spanish message safe to show at the reception desk.</summary>
    public string Message { get; }
    /// <summary>The ficha's first name, returned only when admitted.</summary>
    public string? FirstName { get; }
}
