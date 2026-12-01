using BLL;
using Xunit;

namespace Static_X.Tests;

public sealed class GymSubscriptionCalendarTests
{
    [Theory]
    [InlineData(2024, 1, 31, 1, 2024, 2, 29)]
    [InlineData(2024, 1, 31, 2, 2024, 3, 31)]
    [InlineData(2025, 1, 31, 1, 2025, 2, 28)]
    [InlineData(2024, 2, 29, 12, 2025, 2, 28)]
    [InlineData(2024, 2, 29, 13, 2025, 3, 29)]
    public void Anniversary_ClampsWithoutDriftingOriginalAnchor(int year, int month, int day, int sequence,
        int expectedYear, int expectedMonth, int expectedDay)
    {
        var anchor = new DateTimeOffset(year, month, day, 14, 23, 45, TimeSpan.Zero).AddTicks(123);
        Assert.Equal(new DateTimeOffset(expectedYear, expectedMonth, expectedDay, 14, 23, 45, TimeSpan.Zero).AddTicks(123),
            GymSubscriptionCalendar.Anniversary(anchor, sequence));
    }

    [Fact]
    public void Anniversary_NormalizesToUtcBeforeChoosingCalendarDay()
    {
        var anchor = new DateTimeOffset(2025, 2, 1, 1, 0, 0, TimeSpan.FromHours(3));
        Assert.Equal(new DateTimeOffset(2025, 2, 28, 22, 0, 0, TimeSpan.Zero), GymSubscriptionCalendar.Anniversary(anchor, 1));
    }

    [Fact]
    public void EffectiveBoundary_AddsAllPausesWithoutChangingCalendarAnchor()
    {
        var anchor = new DateTimeOffset(2024, 1, 31, 0, 0, 0, TimeSpan.Zero);
        Assert.Equal(new DateTimeOffset(2024, 3, 3, 12, 0, 0, TimeSpan.Zero),
            GymSubscriptionCalendar.EffectiveBoundary(anchor, 1, TimeSpan.FromDays(3.5)));
        Assert.Equal(new DateTimeOffset(2024, 4, 3, 12, 0, 0, TimeSpan.Zero),
            GymSubscriptionCalendar.EffectiveBoundary(anchor, 2, TimeSpan.FromDays(3.5)));
    }

    [Fact]
    public void Calendar_RejectsNegativeSequenceAndPause()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => GymSubscriptionCalendar.Anniversary(DateTimeOffset.UtcNow, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => GymSubscriptionCalendar.EffectiveBoundary(DateTimeOffset.UtcNow, 1, TimeSpan.FromTicks(-1)));
    }
}
