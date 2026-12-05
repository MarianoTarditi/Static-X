using Entity;

namespace BLL;

/// <summary>Defines the Buenos Aires calendar and paid coverage conditions shared by student access and reception.</summary>
internal static class PaymentCoveragePolicy
{
    private static readonly TimeZoneInfo BusinessZone = TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");

    /// <summary>Converts the supplied instant to the local calendar date.</summary>
    internal static DateOnly BusinessDate(DateTimeOffset instant) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, BusinessZone).DateTime);

    /// <summary>Classifies coverage by its exclusive end date, independently of its start.</summary>
    internal static PaymentStatus Status(DateOnly? endExclusive, DateOnly today) =>
        endExclusive is null ? PaymentStatus.NoPayments : today >= endExclusive.Value ? PaymentStatus.Expired :
        endExclusive.Value.DayNumber - today.DayNumber <= 6 ? PaymentStatus.ExpiringSoon : PaymentStatus.Current;

    /// <summary>Checks whether the coverage is current or expiring soon.</summary>
    internal static bool IsCurrent(PaymentStatus status) => status is PaymentStatus.Current or PaymentStatus.ExpiringSoon;

    /// <summary>Checks whether paid coverage has already begun.</summary>
    internal static bool HasStarted(DateOnly start, DateOnly today) => start <= today;
}
