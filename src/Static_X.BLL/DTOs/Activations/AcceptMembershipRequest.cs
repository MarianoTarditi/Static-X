using System.ComponentModel.DataAnnotations;

namespace BLL.DTOs.Activations;

public sealed class AcceptMembershipRequest
{
    [Required, StringLength(64, MinimumLength = 64)]
    public string Token { get; init; } = string.Empty;

    public AcceptMembershipRequest()
    {
    }
}
