using Entity;

namespace BLL;

/// <summary>Defines the Buenos Aires calendar and paid coverage conditions shared by student access and reception.</summary>
internal static class PaymentCoveragePolicy
{
    private static readonly TimeZoneInfo BusinessZone = TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");

    /// <summary>Converts the supplied instant to the local calendar date.</summary>
    internal static DateOnly BusinessDate(DateTimeOffset instant) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, BusinessZone).DateTime);

    /// <summary>Converts the supplied instant to Buenos Aires local time.</summary>
    internal static TimeOnly BusinessTime(DateTimeOffset instant) =>
        TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, BusinessZone).DateTime);

    /// <summary>Converts the start of a Buenos Aires business date to its UTC instant.</summary>
    internal static DateTimeOffset BusinessDayStartUtc(DateOnly date) =>
        new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified), BusinessZone));

    /// <summary>Converts a persisted instant to its canonical Buenos Aires hour.</summary>
    internal static int BusinessHour(DateTimeOffset instant) => TimeZoneInfo.ConvertTime(instant, BusinessZone).Hour;

    /// <summary>Allows UTC-hour aggregation only outside offset-changing rules with a whole-hour base offset.</summary>
    internal static DateTimeOffset? ReportUtcHourAnchor(DateOnly from, DateOnly to)
    {
        // A two-day envelope includes the UTC instants belonging to either local boundary date.
        if (from.DayNumber < 2 || to.DayNumber > DateOnly.MaxValue.DayNumber - 2 ||
            BusinessZone.BaseUtcOffset.Ticks % TimeSpan.TicksPerHour != 0)
            return null;

        var start = from.AddDays(-2).ToDateTime(TimeOnly.MinValue);
        var end = to.AddDays(2).ToDateTime(TimeOnly.MaxValue);
        if (BusinessZone.GetAdjustmentRules().Any(rule => rule.DateStart <= end && rule.DateEnd >= start &&
            (rule.BaseUtcOffsetDelta != TimeSpan.Zero || rule.DaylightDelta != TimeSpan.Zero)))
            return null;

        return new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
    }

    /// <summary>Classifies coverage by its exclusive end date, independently of its start.</summary>
    internal static PaymentStatus Status(DateOnly? endExclusive, DateOnly today) =>
        endExclusive is null ? PaymentStatus.NoPayments : today >= endExclusive.Value ? PaymentStatus.Expired :
        endExclusive.Value.DayNumber - today.DayNumber <= 8 ? PaymentStatus.ExpiringSoon : PaymentStatus.Current;

    /// <summary>Checks whether the coverage is current or expiring soon.</summary>
    internal static bool IsCurrent(PaymentStatus status) => (status == PaymentStatus.Current || status == PaymentStatus.ExpiringSoon);

    /// <summary>Checks whether paid coverage has already begun.</summary>
    internal static bool HasStarted(DateOnly start, DateOnly today) => start <= today;
}
