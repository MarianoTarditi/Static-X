using System.ComponentModel.DataAnnotations;

namespace BLL.DTOs.Accounts;

public sealed class SelectMembershipRequest
{
    [Range(1, int.MaxValue)]
    public int GymId { get; init; }

    public SelectMembershipRequest()
    {
    }
}
