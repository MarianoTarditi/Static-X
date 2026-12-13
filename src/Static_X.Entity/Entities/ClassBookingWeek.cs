namespace Entity;

/// <summary>Defines the Buenos Aires calendar week containing a class start.</summary>
public static class ClassBookingWeek
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");

    /// <summary>Returns the UTC boundaries of the local Monday-to-Monday interval.</summary>
    public static (DateTimeOffset Start, DateTimeOffset End) For(DateTimeOffset classStart)
    {
        var date = TimeZoneInfo.ConvertTime(classStart, Zone).Date;
        var monday = date.AddDays(-((int)date.DayOfWeek + 6) % 7);
        return (TimeZoneInfo.ConvertTimeToUtc(monday, Zone), TimeZoneInfo.ConvertTimeToUtc(monday.AddDays(7), Zone));
    }
}
