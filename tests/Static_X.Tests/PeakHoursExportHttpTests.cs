using System.Net;
using ClosedXML.Excel;
using Entity;
using Xunit;

namespace Static_X.Tests;

public sealed partial class ClassBookingWriteHttpTests
{
    [Fact]
    public async Task PeakHoursExport_UsesSelectedGymAdmittedVisitsAndLeavesAbsentWeekdayAveragesBlank()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using (var scope = Scope(app, out var db))
        {
            db.ReceptionAttempts.AddRange(
                PeakHoursAttempt(1, 1, 16, ReceptionReason.PaidCoverage),
                PeakHoursAttempt(1, 1, 16, ReceptionReason.NoPayment),
                PeakHoursAttempt(1, 1, 15, ReceptionReason.PaidCoverage),
                PeakHoursAttempt(2, 2, 16, ReceptionReason.PaidCoverage));
            await db.SaveChangesAsync();
        }
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        const string route = "/api/reception/report/export";
        var range = new { from = "2026-11-16", to = "2026-11-17" };
        using var denied = await app.PostAsync(trainer, route, range);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using var invalid = await app.PostAsync(admin, route, new { from = range.to, to = range.from });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var response = await app.PostAsync(admin, route, range);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", response.Content.Headers.ContentType?.MediaType);
        using var stream = await response.Content.ReadAsStreamAsync();
        using var workbook = new XLWorkbook(stream);
        var sheet = Assert.Single(workbook.Worksheets);
        Assert.Equal(1, sheet.Cell("D2").GetValue<int>());
        Assert.Equal(1, sheet.Cell("D3").GetValue<int>());
        Assert.Equal(0, sheet.Cell("D4").GetValue<int>());
        Assert.Equal("Lunes", sheet.Cell("A27").GetString());
        Assert.Equal(TimeSpan.FromHours(19), sheet.Cell("B27").GetTimeSpan());
        Assert.Equal(1, sheet.Cell("D27").GetValue<int>());
        Assert.Equal(1m, sheet.Cell("E27").GetValue<decimal>());
        Assert.Equal(0m, sheet.Cell("E8").GetValue<decimal>());
        Assert.Equal("Miércoles", sheet.Cell("A56").GetString());
        Assert.True(sheet.Cell("E56").IsEmpty());
        Assert.Equal(175, sheet.LastRowUsed()!.RowNumber());
    }

    private static ReceptionAttempt PeakHoursAttempt(int gymId, int studentId, int day, ReceptionReason reason) => new()
    {
        GymId = gymId, StudentId = studentId, ActorId = "Trainer", Reason = reason,
        BusinessDate = new DateOnly(2026, 11, day), OccurredAt = new DateTimeOffset(2026, 11, day, 22, 0, 0, TimeSpan.Zero)
    };
}
