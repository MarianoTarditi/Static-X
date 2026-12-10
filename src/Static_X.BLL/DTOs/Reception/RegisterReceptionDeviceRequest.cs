using System.ComponentModel.DataAnnotations;

namespace BLL.DTOs.Reception;

/// <summary>Names the reception device to register in the selected gym.</summary>
public sealed class RegisterReceptionDeviceRequest
{
    public RegisterReceptionDeviceRequest() { }

    [Required(ErrorMessage = "Indique el nombre de la tablet.")]
    [StringLength(80, ErrorMessage = "El nombre de la tablet no puede superar los 80 caracteres.")]
    public string Name { get; init; } = string.Empty;
}
