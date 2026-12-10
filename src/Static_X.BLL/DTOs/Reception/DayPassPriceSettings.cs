namespace BLL.DTOs.Reception;

/// <summary>Contains the configured day pass price, with zero disabling new sales.</summary>
public sealed class DayPassPriceSettings
{
    public DayPassPriceSettings() { }
    public required long AmountCents { get; init; }
}
