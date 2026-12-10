namespace BLL.DTOs.Gyms;

/// <summary>Defines an amount in ARS cents and the first renewal date to which it applies.</summary>
public sealed class ScheduleGymPlanPriceRequest
{
    public ScheduleGymPlanPriceRequest() { }

    public long AmountCents { get; init; }
    public DateOnly EffectiveFrom { get; init; }
}
