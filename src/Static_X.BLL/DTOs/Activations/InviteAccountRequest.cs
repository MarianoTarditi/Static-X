using System.ComponentModel.DataAnnotations;
using Entity;

namespace BLL.DTOs.Activations;

/// <summary>Requests a pending tenant identity; role, student selection and names never authorize the caller.</summary>
public sealed class InviteAccountRequest
{
    [Required, MaxLength(128)]
    public string Key { get; init; }
    [Required]
    public string Email { get; init; }
    public AccountRole Role { get; init; }
    public int? StudentId { get; init; }
    /// <summary>Required for Trainer invitations and for Student invitations that create a new ficha.</summary>
    [MaxLength(100)]
    public string? FirstName { get; init; }
    /// <summary>Required for Trainer invitations and for Student invitations that create a new ficha.</summary>
    [MaxLength(100)]
    public string? LastName { get; init; }
    /// <summary>Required only for Student invitations that create a new ficha; never stored or returned in plain.</summary>
    public string? Dni { get; init; }

    public InviteAccountRequest(string key, string email, AccountRole role, int? studentId = null, string? firstName = null, string? lastName = null,
        string? dni = null)
    {
        Dni = dni;
        FirstName = firstName;
        LastName = lastName;
        Key = key;
        Email = email;
        Role = role;
        StudentId = studentId;
    }
}
