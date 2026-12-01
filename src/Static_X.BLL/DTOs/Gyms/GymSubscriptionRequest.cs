using System.ComponentModel.DataAnnotations;

namespace BLL.DTOs.Gyms;

/// <summary>A manually authorized subscription operation; monetary values are ARS cents.</summary>
public sealed class GymSubscriptionRequest
{
    [Required]
    public string Action { get; init; } = string.Empty;
    public Guid Key { get; init; }
    public long AmountCents { get; init; }
    public DateTimeOffset? ReceivedAt { get; init; }

    public GymSubscriptionRequest() { }
}
