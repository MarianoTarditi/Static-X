using System.ComponentModel.DataAnnotations;

namespace BLL.DTOs.Classes;

/// <summary>Specifies whether a booked student attended.</summary>
public sealed class ClassAttendanceRequest
{
    public ClassAttendanceRequest() { }

    [Required(ErrorMessage = "Indique si el alumno estuvo presente.")]
    public bool? Present { get; set; }
}
