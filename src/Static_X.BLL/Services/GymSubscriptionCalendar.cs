namespace BLL;

/// <summary>Calculates monthly UTC anniversaries without losing the original day through end-of-month adjustments.</summary>
public static class GymSubscriptionCalendar
{
    /// <summary>Gets the anniversary from the original anchor while preserving UTC time and precision.</summary>
    public static DateTimeOffset Anniversary(DateTimeOffset anchor, int sequence)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sequence);
        return anchor.ToUniversalTime().AddMonths(sequence);
    }

    /// <summary>Shifts the anniversary by accumulated pause duration without modifying its anchor.</summary>
    public static DateTimeOffset EffectiveBoundary(DateTimeOffset anchor, int sequence, TimeSpan pausedDuration)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pausedDuration.Ticks);
        return Anniversary(anchor, sequence).Add(pausedDuration);
    }
}
