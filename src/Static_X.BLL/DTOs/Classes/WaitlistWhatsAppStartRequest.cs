using System.ComponentModel.DataAnnotations;

namespace BLL.DTOs.Classes;

/// <summary>Expresses explicit authorization for the expected sender in the selected gym only.</summary>
public sealed class WaitlistWhatsAppStartRequest
{
    public WaitlistWhatsAppStartRequest() { }
    public WaitlistWhatsAppStartRequest(string phone, bool authorize) { Phone = phone; Authorize = authorize; }

    [Required(ErrorMessage = "Ingrese el número de WhatsApp en formato internacional.")]
    [RegularExpression(@"^\+[1-9][0-9]{1,14}$", ErrorMessage = "Ingrese un número internacional válido, con + y hasta 15 dígitos.")]
    public string Phone { get; set; } = string.Empty;
    public bool Authorize { get; set; }
}
